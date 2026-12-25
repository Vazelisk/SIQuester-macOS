using SIQuester.ViewModel.Contracts;
using SIStorage.Service.Contract;
using SIStorage.Service.Contract.Models;
using SIStorage.Service.Contract.Requests;
using SIStorage.Service.Contract.Responses;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Imitates the online question database.
/// </summary>
internal sealed class FakeTourDatabase : IChgkDbClient
{
    /// <summary>
    /// Pages by their keys.
    /// </summary>
    public Dictionary<string, string> Pages { get; } = [];

    public List<string> Requests { get; } = [];

    public bool IsOffline { get; set; }

    public Uri? ServiceUri { get; } = new("https://db.example.com");

    public async Task<XmlDocument> GetXmlAsync(string name, CancellationToken cancellationToken)
    {
        Requests.Add(name);
        await Task.Delay(20, cancellationToken);

        if (IsOffline)
        {
            throw new HttpRequestException("No such host is known.", new SocketException((int)SocketError.HostNotFound));
        }

        var document = new XmlDocument();
        document.LoadXml(Pages[name]);
        return document;
    }

    /// <summary>
    /// Creates a page with a list of tours.
    /// </summary>
    public static string CreateList(params (string title, string type, string file)[] tours) => $"<tournament>{string.Concat(tours.Select(tour =>
        $"<tour><Title>{tour.title}</Title><PlayedAt>2024-05-01</PlayedAt><QuestionsNum>2</QuestionsNum><ChildrenNum>3</ChildrenNum><Type>{tour.type}</Type><FileName>{tour.file}</FileName></tour>"))}</tournament>";
}

/// <summary>
/// Imitates the online package library.
/// </summary>
internal sealed class FakeLibrary : ISIStorageServiceClient, IFacetsApi, IPackagesApi
{
    public List<PackageFilters> Requests { get; } = [];

    public List<PackageSelectionParameters> Orders { get; } = [];

    public List<Package> Items { get; } = [];

    public bool IsOffline { get; set; }

    public IInfoApi Info => throw new NotSupportedException();

    public IAdminApi Admin => throw new NotSupportedException();

    public IFacetsApi Facets => this;

    public IPackagesApi Packages => this;

    private async Task<T> RespondAsync<T>(T value, CancellationToken cancellationToken)
    {
        await Task.Delay(20, cancellationToken);
        return IsOffline ? throw new HttpRequestException("No such host is known.") : value;
    }

    public Task<Publisher[]> GetPublishersAsync(int? languageId = null, CancellationToken cancellationToken = default) =>
        RespondAsync(new Publisher[] { new(1, "Издательство вопросов"), new(2, "Клуб знатоков") }, cancellationToken);

    public Task<Author[]> GetAuthorsAsync(int? languageId = null, CancellationToken cancellationToken = default) =>
        RespondAsync(new Author[] { new(10, "Иван Петров"), new(11, "Анна Сидорова") }, cancellationToken);

    public Task<Tag[]> GetTagsAsync(int? languageId = null, CancellationToken cancellationToken = default) =>
        RespondAsync(new Tag[] { new(20, "Кино"), new(21, "Музыка") }, cancellationToken);

    public Task<Restriction[]> GetRestrictionsAsync(CancellationToken cancellationToken = default) =>
        RespondAsync(new Restriction[] { new(30, "Age", "18+") }, cancellationToken);

    public Task<Language[]> GetLanguagesAsync(CancellationToken cancellationToken = default) =>
        RespondAsync(new Language[] { new(40, "ru-RU"), new(41, "en-US") }, cancellationToken);

    public Task<PackagesPage> GetPackagesAsync(PackageFilters packageFilters, PackageSelectionParameters packageSelectionParameters, CancellationToken cancellationToken = default)
    {
        Requests.Add(packageFilters);
        Orders.Add(packageSelectionParameters);

        var items = Items
            .Where(item => packageFilters.PublisherId == null || item.PublisherId == packageFilters.PublisherId)
            .Where(item => packageFilters.TagIds == null || packageFilters.TagIds.All(item.TagIds.Contains))
            .Where(item => string.IsNullOrEmpty(packageFilters.SearchText) || item.Name!.Contains(packageFilters.SearchText, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        return RespondAsync(new PackagesPage { Packages = items, Total = items.Length }, cancellationToken);
    }

    public Task<Package> GetPackageAsync(Guid packageId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<Package> GetRandomPackageAsync(RandomPackageParameters randomPackageParameters, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>
/// Local server which returns one file for any request.
/// </summary>
internal sealed class FileServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    public Uri Address { get; }

    public FileServer(string path)
    {
        _listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/package.siq");
        _ = Task.Run(() => ServeAsync(File.ReadAllBytes(path)));
    }

    private async Task ServeAsync(byte[] data)
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync();
                using var stream = client.GetStream();
                var buffer = new byte[8192];
                _ = await stream.ReadAsync(buffer);
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n"));
                await stream.WriteAsync(data);
            }
        }
        catch (Exception exc) when (exc is SocketException or ObjectDisposedException)
        {
            // The server has been stopped
        }
    }

    public void Dispose() => _listener.Stop();
}
