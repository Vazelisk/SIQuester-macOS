using System.Buffers.Binary;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Reads the length of audio and video files without a media library. Supports formats allowed in packages: MP3, OPUS and MP4.
/// </summary>
internal static class MediaDuration
{
    /// <summary>
    /// Bit rates (kbit/s) of MPEG Layer III: MPEG 1 and MPEG 2/2.5.
    /// </summary>
    private static readonly int[][] BitRates =
    [
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320],
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]
    ];

    private static readonly int[] SampleRates = [44100, 48000, 32000];

    /// <summary>
    /// Gets the length of the file or null if it cannot be determined.
    /// </summary>
    /// <param name="stream">File content. A stream without seeking is read into memory.</param>
    /// <param name="fileName">File name. Its extension defines the format.</param>
    public static TimeSpan? TryGet(Stream stream, string fileName)
    {
        try
        {
            if (!stream.CanSeek)
            {
                var copy = new MemoryStream();
                stream.CopyTo(copy);
                copy.Position = 0;
                stream = copy;
            }

            return Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".mp3" => GetMp3Duration(stream),
                ".opus" => GetOpusDuration(stream),
                ".mp4" => GetMp4Duration(stream, stream.Length),
                _ => null
            };
        }
        catch (Exception exc) when (exc is IOException or InvalidDataException)
        {
            return null;
        }
    }

    #region MP3

    private static TimeSpan? GetMp3Duration(Stream stream)
    {
        var header = new byte[10];

        if (stream.ReadAtLeast(header, header.Length, false) < header.Length)
        {
            return null;
        }

        // An ID3v2 tag goes before the sound. Its size is written by 7 bits in every byte
        var start = header.AsSpan(0, 3).SequenceEqual("ID3"u8)
            ? 10 + ((header[6] & 0x7F) << 21 | (header[7] & 0x7F) << 14 | (header[8] & 0x7F) << 7 | header[9] & 0x7F)
            : 0L;

        stream.Position = start;
        var buffer = new byte[16 * 1024];
        var length = stream.ReadAtLeast(buffer, buffer.Length, false);

        for (var i = 0; i + 4 <= length; i++)
        {
            if (TryReadFrame(buffer.AsSpan(i, length - i), out var bitRate, out var sampleRate, out var samples, out var frameCount))
            {
                return frameCount > 0
                    ? TimeSpan.FromSeconds((double)frameCount * samples / sampleRate)
                    : TimeSpan.FromSeconds((stream.Length - start - i) * 8.0 / (bitRate * 1000));
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a frame header. The first frame of a file with a variable bit rate contains the number of frames.
    /// </summary>
    private static bool TryReadFrame(ReadOnlySpan<byte> data, out int bitRate, out int sampleRate, out int samples, out int frameCount)
    {
        (bitRate, sampleRate, samples, frameCount) = (0, 0, 0, 0);

        var version = data[1] >> 3 & 3; // 3 - MPEG 1, 2 - MPEG 2, 0 - MPEG 2.5
        var layer = data[1] >> 1 & 3; // 1 - Layer III
        var bitRateIndex = data[2] >> 4;
        var sampleRateIndex = data[2] >> 2 & 3;

        if (data[0] != 0xFF || (data[1] & 0xE0) != 0xE0 || version == 1 || layer != 1 || bitRateIndex is 0 or 15 || sampleRateIndex == 3)
        {
            return false;
        }

        var isFirstVersion = version == 3;
        bitRate = BitRates[isFirstVersion ? 0 : 1][bitRateIndex];
        sampleRate = SampleRates[sampleRateIndex] >> (isFirstVersion ? 0 : version == 2 ? 1 : 2);
        samples = isFirstVersion ? 1152 : 576;

        var isMono = data[3] >> 6 == 3;
        var tag = 4 + (isFirstVersion ? (isMono ? 17 : 32) : (isMono ? 9 : 17));

        if (data.Length >= tag + 12
            && (data.Slice(tag, 4).SequenceEqual("Xing"u8) || data.Slice(tag, 4).SequenceEqual("Info"u8))
            && (data[tag + 7] & 1) != 0)
        {
            frameCount = BinaryPrimitives.ReadInt32BigEndian(data[(tag + 8)..]);
        }

        return true;
    }

    #endregion

    /// <summary>
    /// The last page of an Ogg file contains the total number of samples. Opus always uses 48 kHz.
    /// </summary>
    private static TimeSpan? GetOpusDuration(Stream stream)
    {
        const int maxPageSize = 65307;
        const int sampleRate = 48000;

        var buffer = new byte[(int)Math.Min(stream.Length, maxPageSize * 2)];
        stream.Position = stream.Length - buffer.Length;
        stream.ReadExactly(buffer);

        var page = buffer.AsSpan().LastIndexOf("OggS"u8);

        return page > -1 && page + 14 <= buffer.Length
            ? TimeSpan.FromSeconds((double)BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(page + 6)) / sampleRate)
            : null;
    }

    /// <summary>
    /// The movie header ("moov/mvhd") contains the length of an MP4 file.
    /// </summary>
    private static TimeSpan? GetMp4Duration(Stream stream, long end)
    {
        var header = new byte[16];

        while (stream.Position + 8 <= end)
        {
            var start = stream.Position;
            stream.ReadExactly(header, 0, 8);
            var size = (long)BinaryPrimitives.ReadUInt32BigEndian(header);

            if (size == 1)
            {
                stream.ReadExactly(header, 8, 8);
                size = BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(8));
            }
            else if (size == 0)
            {
                size = end - start;
            }

            if (header.AsSpan(4, 4).SequenceEqual("moov"u8))
            {
                return GetMp4Duration(stream, start + size);
            }

            if (header.AsSpan(4, 4).SequenceEqual("mvhd"u8))
            {
                return ReadMovieHeader(stream);
            }

            if (size < 8)
            {
                return null;
            }

            stream.Position = start + size;
        }

        return null;
    }

    private static TimeSpan? ReadMovieHeader(Stream stream)
    {
        var data = new byte[32];
        stream.ReadExactly(data, 0, 1);
        var isLong = data[0] == 1;

        // Flags and two dates are skipped
        stream.Position += 3 + (isLong ? 16 : 8);
        stream.ReadExactly(data, 0, isLong ? 12 : 8);

        var timeScale = BinaryPrimitives.ReadUInt32BigEndian(data);
        var duration = isLong ? BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(4)) : BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4));

        return timeScale > 0 ? TimeSpan.FromSeconds((double)duration / timeScale) : null;
    }
}
