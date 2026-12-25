using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// External media on servers which do not answer. The editor must go on working.
/// </summary>
internal sealed class SlowNetworkTests
{
    /// <summary>
    /// Accepts connections and never finishes its answers.
    /// </summary>
    private sealed class SilentServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _clients = [];
        private readonly string? _answer;

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <param name="answer">Beginning of every answer. By default, there are no answers at all.</param>
        public SilentServer(string? answer = null)
        {
            _answer = answer;
            _listener.Start();
            _ = AcceptAsync();
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    _clients.Add(client);

                    if (_answer != null)
                    {
                        _ = await client.GetStream().ReadAsync(new byte[4096]).ConfigureAwait(false);
                        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(_answer)).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception exc) when (exc is SocketException or ObjectDisposedException or IOException)
            {
                // The server has been stopped
            }
        }

        public void Dispose()
        {
            _listener.Stop();
            _clients.ForEach(client => client.Close());
        }
    }

    private const string UnfinishedPicture = "HTTP/1.1 200 OK\r\nContent-Type: image/jpeg\r\nContent-Length: 1000000\r\n\r\nabc";

    /// <summary>
    /// Creates a package where the first questions refer to pictures on the server and the last one has its own picture.
    /// </summary>
    private static string CreatePackage(int port, int linkCount)
    {
        var path = TestPackages.CreateSimple(1, 1, linkCount + 1);
        using var document = SIDocument.Load(File.Open(path, FileMode.Open, FileAccess.ReadWrite), false);
        var questions = document.Package.Rounds[0].Themes[0].Questions;

        for (var i = 0; i < linkCount; i++)
        {
            questions[i].Parameters[QuestionParameterNames.Question].ContentValue![0] = new ContentItem { Type = ContentTypes.Image, Value = $"http://127.0.0.1:{port}/{i}.jpg" };
        }

        document.Images.AddFileAsync("own.png", new MemoryStream(TestPackages.Picture)).GetAwaiter().GetResult();
        questions[linkCount].Parameters[QuestionParameterNames.Question].ContentValue![0] = new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "own.png" };
        document.Save();
        return path;
    }

    [AvaloniaTest]
    public async Task OwnPictures_AreShown_WhileServerIsSilent()
    {
        using var server = new SilentServer();
        using var host = await AppHost.StartAsync(CreatePackage(server.Port, 9));
        (AppSettings.Default.FlatScale, AppSettings.Default.FlatLayoutMode, AppSettings.Default.View) = (FlatScale.Question, FlatLayoutMode.List, ViewMode.Flat);

        bool isOwn(MediaImage image) => image.IsEffectivelyVisible && image.Media is { } media && !media.Uri.StartsWith("http", StringComparison.Ordinal);
        await host.WaitAsync(() => host.Window.GetVisualDescendants().OfType<MediaImage>().Any(image => isOwn(image) && image.Source != null), 5000);
    }

    [AvaloniaTest]
    public async Task Links_AreChecked_WhilePackageIsEdited()
    {
        using var server = new SilentServer();
        using var host = await AppHost.StartAsync(CreatePackage(server.Port, 3));
        var document = host.Document;
        document.IsSideOpened = true;
        document.SideIndex = 6;
        await host.LayoutAsync(300);

        document.Package.Rounds[0].Themes[0].AddQuestion.Execute(null);

        // All links are checked at once, so the time does not depend on their number
        await host.WaitAsync(() => document.Statistics.Result.Length > 0 || host.Messages.Count > 0, 12000);
        Assert.That(host.Messages, Is.Empty);
        Assert.That(document.Statistics.Warnings.Count(warning => warning.Title.Contains("http://127.0.0.1")), Is.EqualTo(3));
    }

    [AvaloniaTest]
    public async Task Download_IsInterrupted_WhenServerIsSilent()
    {
        var timeout = QDocument.DownloadTimeout;
        QDocument.DownloadTimeout = TimeSpan.FromSeconds(1);

        try
        {
            using var server = new SilentServer(UnfinishedPicture);
            using var host = await AppHost.StartAsync(CreatePackage(server.Port, 1));
            var document = host.Document;

            document.DownloadAllExternalMedia.Execute(null);
            await host.WaitAsync(() => !document.IsDownloading, 8000);
            await host.WaitAsync(() => host.Messages.Count > 0);
            Assert.That(host.Messages.Single(), Does.Contain("Сервер не ответил вовремя"));
            Assert.That(document.Changed, Is.False);
        }
        finally
        {
            QDocument.DownloadTimeout = timeout;
        }
    }

    [AvaloniaTest]
    public async Task ClosedPackage_HasNoMessagesAboutDownload()
    {
        using var server = new SilentServer(UnfinishedPicture);
        using var host = await AppHost.StartAsync(CreatePackage(server.Port, 1));
        var document = host.Document;

        document.DownloadAllExternalMedia.Execute(null);
        await host.LayoutAsync(200);
        await document.Close.ExecuteAsync(null);
        server.Dispose();

        await host.WaitAsync(() => !document.IsDownloading, 8000);
        await host.LayoutAsync();
        Assert.That(host.Messages, Is.Empty);
    }
}
