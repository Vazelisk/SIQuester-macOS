using NUnit.Framework;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SkiaSharp;
using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Creates real video files. Frames are compressed by a browser, the container is written here, so the time of every frame is known exactly.
/// </summary>
/// <remarks>
/// Every frame shows its number: twelve white or black squares are its binary digits.
/// </remarks>
internal sealed class FrameGrabberVideo : IAsyncDisposable
{
    private const int DigitCount = 12;

    private static readonly byte[] Matrix = [.. new[] { 0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000 }.SelectMany(GetBytes)];

    /// <summary>
    /// Draws and compresses frames. Returns a description of the codec and compressed frames.
    /// </summary>
    private const string EncodingScript = """
        (async options => {
            const canvas = new OffscreenCanvas(options.width, options.height), context = canvas.getContext('2d');
            const toBase64 = bytes => { let text = ''; for (let i = 0; i < bytes.length; i += 8192) text += String.fromCharCode(...bytes.subarray(i, i + 8192)); return btoa(text); };
            const frames = [];
            let description = '';

            const encoder = new VideoEncoder({
                output: (chunk, metadata) => {
                    const data = new Uint8Array(chunk.byteLength);
                    chunk.copyTo(data);
                    frames.push({ isKey: chunk.type === 'key', data: toBase64(data) });
                    if (metadata?.decoderConfig?.description) description = toBase64(new Uint8Array(metadata.decoderConfig.description));
                },
                error: error => { throw error; }
            });

            encoder.configure({ codec: 'avc1.640028', width: options.width, height: options.height, framerate: options.rate, bitrate: 1500000, latencyMode: 'realtime' });

            for (let i = 0; i < options.count; i++) {
                const isBlack = i >= options.blackFrom && i < options.blackTo;
                context.fillStyle = isBlack ? '#000' : `hsl(${i * 7 % 360} 60% 45%)`;
                context.fillRect(0, 0, options.width, options.height);

                for (let digit = 0; !isBlack && digit < options.digits; digit++) {
                    context.fillStyle = i >> digit & 1 ? '#fff' : '#000';
                    context.fillRect(digit * options.width / options.digits, options.height / 2, options.width / options.digits, options.height / 4);
                }

                const frame = new VideoFrame(canvas, { timestamp: Math.round(i * 1e6 / options.rate) });
                encoder.encode(frame, { keyFrame: i % options.keyInterval === 0 });
                frame.close();

                while (encoder.encodeQueueSize > 8) await new Promise(resolve => setTimeout(resolve, 1));
            }

            await encoder.flush();
            return JSON.stringify({ description, frames });
        })
        """;

    /// <summary>
    /// Records a video by the usual browser recorder: such files do not contain their duration.
    /// </summary>
    private const string RecordingScript = """
        (async milliseconds => {
            const canvas = document.createElement('canvas'), context = canvas.getContext('2d');
            [canvas.width, canvas.height] = [320, 180];
            const parts = [];
            const recorder = new MediaRecorder(canvas.captureStream(25), { mimeType: 'video/webm;codecs=vp8' });
            recorder.ondataavailable = e => parts.push(e.data);
            const finished = new Promise(resolve => recorder.onstop = resolve);
            recorder.start();

            for (const start = performance.now(); performance.now() - start < milliseconds; await new Promise(resolve => setTimeout(resolve, 40))) {
                context.fillStyle = `hsl(${(performance.now() - start) / 5 % 360} 60% 45%)`;
                context.fillRect(0, 0, 320, 180);
                context.fillStyle = '#fff';
                context.fillRect((performance.now() - start) / milliseconds * 300, 60, 40, 60);
            }

            recorder.stop();
            await finished;
            const reader = new FileReader();
            await new Promise(resolve => { reader.onload = resolve; reader.readAsDataURL(new Blob(parts)); });
            return reader.result.substring(reader.result.indexOf(',') + 1);
        })
        """;

    /// <summary>
    /// Files which have been already created in this process: starting of a browser takes most of the time.
    /// </summary>
    private static readonly Dictionary<Options, string> Files = [];

    private readonly LocalContentServer _server;
    private readonly HeadlessBrowser _browser;

    private FrameGrabberVideo(LocalContentServer server, HeadlessBrowser browser) => (_server, _browser) = (server, browser);

    /// <summary>
    /// Opens a browser which can create videos: compression is available only for pages of a local server.
    /// </summary>
    public static async Task<FrameGrabberVideo> OpenAsync()
    {
        if (string.IsNullOrEmpty(HeadlessBrowser.ExecutablePath))
        {
            Assert.Ignore("SIQ_BROWSER is not set");
        }

        // The server must not depend on the UI thread of the current test
        var server = await Task.Run(() => new LocalContentServer());
        var browser = await HeadlessBrowser.OpenAsync(server.AddPage("encoder", "<!DOCTYPE html><title>Encoder</title>"), TestEnvironment.CreateFolder(), 400, 300);
        var result = new FrameGrabberVideo(server, browser);

        for (var i = 0; i < 100 && (bool?)await browser.EvaluateAsync("typeof VideoEncoder === 'function' && document.title === 'Encoder'") != true; i++)
        {
            await Task.Delay(50);
        }

        return result;
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync(_browser);
        _server.Dispose();
    }

    /// <summary>
    /// Asks the browser to close itself: it is several times faster than killing of all its processes.
    /// </summary>
    public static async Task CloseAsync(HeadlessBrowser browser)
    {
        try
        {
            await browser.SendAsync("Browser.close");
            await Task.Delay(300);
        }
        catch (Exception exc) when (exc is WebSocketException or InvalidOperationException or IOException)
        {
            // The connection has been closed earlier than the answer came
        }

        browser.Dispose();
    }

    /// <summary>
    /// Gets files with the provided parameters.
    /// </summary>
    public static async Task<string[]> GetAsync(params Options[] options)
    {
        if (options.Any(item => !Files.ContainsKey(item)))
        {
            await using var encoder = await OpenAsync();

            foreach (var item in options.Except(Files.Keys).ToArray())
            {
                Files[item] = await encoder.CreateAsync($"video{Files.Count}.mp4", item);
            }
        }

        return [.. options.Select(item => Files[item])];
    }

    /// <summary>
    /// Parameters of a video.
    /// </summary>
    public sealed record Options
    {
        public int Width { get; init; } = 320;

        public int Height { get; init; } = 180;

        public int Count { get; init; } = 250;

        /// <summary>
        /// Number of time units in a second. Usual encoders select such a value for 25 frames per second.
        /// </summary>
        public int TimeScale { get; init; } = 12800;

        /// <summary>
        /// Number of time units in a frame.
        /// </summary>
        public int FrameLength { get; init; } = 512;

        public int KeyInterval { get; init; } = 50;

        /// <summary>
        /// The description of the video is written before the data. Otherwise, a player has to look for it at the end of the file.
        /// </summary>
        public bool IsHeaderFirst { get; init; } = true;

        /// <summary>
        /// Black frames: the first one and the one after the last.
        /// </summary>
        public (int From, int To) Black { get; init; }

        public double Rate => (double)TimeScale / FrameLength;
    }

    /// <summary>
    /// Creates an MP4 file.
    /// </summary>
    private async Task<string> CreateAsync(string name, Options options)
    {
        var parameters = JsonSerializer.Serialize(new
        {
            width = options.Width,
            height = options.Height,
            count = options.Count,
            rate = options.Rate,
            keyInterval = options.KeyInterval,
            digits = DigitCount,
            blackFrom = options.Black.From,
            blackTo = options.Black.To
        });

        var result = JsonNode.Parse((string)(await _browser.EvaluateAsync($"{EncodingScript}({parameters})"))!)!;
        var frames = result["frames"]!.AsArray().Select(frame => (IsKey: (bool)frame!["isKey"]!, Data: Convert.FromBase64String((string)frame["data"]!))).ToArray();

        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        await File.WriteAllBytesAsync(path, CreateFile(options, Convert.FromBase64String((string)result["description"]!), frames));
        return path;
    }

    /// <summary>
    /// Records a WebM file without duration.
    /// </summary>
    public async Task<string> RecordAsync(string name, int milliseconds)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        await File.WriteAllBytesAsync(path, Convert.FromBase64String((string)(await _browser.EvaluateAsync($"{RecordingScript}({milliseconds})"))!));
        return path;
    }

    /// <summary>
    /// Reads the number of the frame from its picture.
    /// </summary>
    public static int ReadNumber(byte[] picture)
    {
        using var bitmap = SKBitmap.Decode(picture);

        return Enumerable.Range(0, DigitCount)
            .Where(digit => bitmap.GetPixel((int)((digit + 0.5) * bitmap.Width / DigitCount), (int)(bitmap.Height * 0.625)).Red > 128)
            .Sum(digit => 1 << digit);
    }

    #region MP4

    private static byte[] CreateFile(Options options, byte[] description, (bool IsKey, byte[] Data)[] frames)
    {
        var type = Box("ftyp", Encoding.ASCII.GetBytes("isom"), GetBytes(0x200), Encoding.ASCII.GetBytes("isomiso2avc1mp41"));
        var data = Box("mdat", [.. frames.Select(frame => frame.Data)]);

        // The size of the description does not depend on positions of frames
        var headerLength = options.IsHeaderFirst ? CreateHeader(options, description, frames, 0).Length : 0;
        var header = CreateHeader(options, description, frames, type.Length + headerLength + 8);

        return options.IsHeaderFirst ? [.. type, .. header, .. data] : [.. type, .. data, .. header];
    }

    private static byte[] CreateHeader(Options options, byte[] description, (bool IsKey, byte[] Data)[] frames, long dataStart)
    {
        var duration = frames.Length * options.FrameLength;
        var positions = new long[frames.Length];

        for (var i = 0; i < frames.Length; i++)
        {
            positions[i] = dataStart;
            dataStart += frames[i].Data.Length;
        }

        var keys = frames.Index().Where(item => item.Item.IsKey).Select(item => item.Index + 1).ToArray();

        var sample = Box("avc1",
            new byte[6], GetBytes((short)1), new byte[16], GetBytes((short)options.Width), GetBytes((short)options.Height),
            GetBytes(0x480000), GetBytes(0x480000), new byte[4], GetBytes((short)1), new byte[32], GetBytes((short)24), GetBytes((short)-1),
            Box("avcC", description));

        var table = Box("stbl",
            FullBox("stsd", 0, GetBytes(1), sample),
            FullBox("stts", 0, GetBytes(1), GetBytes(frames.Length), GetBytes(options.FrameLength)),
            FullBox("stss", 0, [GetBytes(keys.Length), .. keys.Select(GetBytes)]),
            FullBox("stsc", 0, GetBytes(1), GetBytes(1), GetBytes(1), GetBytes(1)),
            FullBox("stsz", 0, [GetBytes(0), GetBytes(frames.Length), .. frames.Select(frame => GetBytes(frame.Data.Length))]),
            FullBox("co64", 0, [GetBytes(frames.Length), .. positions.Select(position => (byte[])[.. GetBytes((int)(position >> 32)), .. GetBytes((int)position)])]));

        var information = Box("minf",
            FullBox("vmhd", 1, new byte[8]),
            Box("dinf", FullBox("dref", 0, GetBytes(1), FullBox("url ", 1))),
            table);

        var media = Box("mdia",
            FullBox("mdhd", 0, new byte[8], GetBytes(options.TimeScale), GetBytes(duration), GetBytes(0x55C40000)),
            FullBox("hdlr", 0, new byte[4], Encoding.ASCII.GetBytes("vide"), new byte[12], Encoding.ASCII.GetBytes("video\0")),
            information);

        var track = Box("trak",
            FullBox("tkhd", 3, new byte[8], GetBytes(1), new byte[4], GetBytes(duration), new byte[16], Matrix, GetBytes(options.Width << 16), GetBytes(options.Height << 16)),
            media);

        return Box("moov",
            FullBox("mvhd", 0, new byte[8], GetBytes(options.TimeScale), GetBytes(duration), GetBytes(0x10000), GetBytes((short)0x100), new byte[10], Matrix, new byte[24], GetBytes(2)),
            track);
    }

    private static byte[] Box(string type, params byte[][] content)
    {
        byte[] data = [.. content.SelectMany(part => part)];
        return [.. GetBytes(data.Length + 8), .. Encoding.ASCII.GetBytes(type), .. data];
    }

    private static byte[] FullBox(string type, int flags, params byte[][] content) => Box(type, [GetBytes(flags), .. content]);

    private static byte[] GetBytes(int value)
    {
        var result = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(result, value);
        return result;
    }

    private static byte[] GetBytes(short value)
    {
        var result = new byte[2];
        BinaryPrimitives.WriteInt16BigEndian(result, value);
        return result;
    }

    #endregion
}
