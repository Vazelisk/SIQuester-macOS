using Avalonia.Threading;
using SIQuester.Mac.Services;
using System.Text.Json;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Message of the player page.
/// </summary>
/// <param name="Type">Message type.</param>
/// <param name="Version">Version of the page which has been loaded.</param>
/// <param name="Id">Identifies one loading of the page.</param>
/// <param name="Key">Pressed key.</param>
/// <param name="Code">Physical key, does not depend on the keyboard layout.</param>
/// <param name="Kind">Media type.</param>
/// <param name="Duration">Media length in seconds.</param>
/// <param name="Message">Error text.</param>
/// <param name="Width">Page width.</param>
/// <param name="Height">Page height.</param>
/// <param name="UserAgent">Browser name and version.</param>
internal sealed record PlayerPageMessage(
    string Type,
    int Version = 0,
    string? Id = null,
    string? Key = null,
    string? Code = null,
    string? Kind = null,
    double Duration = 0,
    string? Message = null,
    int Width = 0,
    int Height = 0,
    string? UserAgent = null);

/// <summary>
/// The player page opened in the built-in view or in a browser.
/// </summary>
/// <remarks>
/// The page is loaded again for every question, because it may use only files and links of its question. Its address is not changed.
/// </remarks>
internal sealed class PlayerPage : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly PlayerSite _site;
    private int _version;
    private string? _loadingId;

    internal PlayerPage(PlayerSite site, LocalChannel channel, string name, string address)
    {
        _site = site;
        Channel = channel;
        Name = name;
        Address = new Uri(address);
        channel.MessageReceived += OnChannelMessage;
    }

    internal LocalChannel Channel { get; }

    /// <summary>
    /// Name of the page on the site.
    /// </summary>
    internal string Name { get; }

    /// <summary>
    /// Page address.
    /// </summary>
    public Uri Address { get; }

    /// <summary>
    /// Is the page loaded and ready to show the question.
    /// </summary>
    public bool IsConnected { get; private set; }

    /// <summary>
    /// Has the user closed the page.
    /// </summary>
    public bool IsClosed { get; private set; }

    /// <summary>
    /// Raised in the UI thread when the page sends a message.
    /// </summary>
    public event Action<PlayerPage, PlayerPageMessage>? MessageReceived;

    /// <summary>
    /// Sends the message to the page. Paths of local files must be already replaced.
    /// </summary>
    internal void Send(string message) => Channel.Send(message);

    /// <summary>
    /// Brings the page which has just been loaded to the current state of the question.
    /// </summary>
    public void Restore(IEnumerable<string> messages)
    {
        IsConnected = true;

        foreach (var message in messages)
        {
            Send(_site.PublishMedia(message));
        }
    }

    /// <summary>
    /// Loads the page again for another question.
    /// </summary>
    public void Reload(PlayerMedia media)
    {
        _site.Publish(this, media, ++_version);

        if (IsConnected)
        {
            Send(PlayerMessages.Reload);
        }

        IsConnected = false;
        _loadingId = null;
    }

    private void OnChannelMessage(string json)
    {
        try
        {
            if (JsonSerializer.Deserialize<PlayerPageMessage>(json, JsonOptions) is { Type: not null } message)
            {
                Dispatcher.UIThread.Post(() => ProcessMessage(message));
            }
        }
        catch (JsonException exc)
        {
            FileLog.Write("Warning", nameof(PlayerPage), exc.Message);
        }
    }

    private void ProcessMessage(PlayerPageMessage message)
    {
        switch (message.Type)
        {
            case "ready" when message.Version != _version:
                // The question has been changed while the page was being loaded
                Send(PlayerMessages.Reload);
                return;

            case "ready":
                _loadingId = message.Id;
                IsClosed = false;
                break;

            case "closed" when message.Id != _loadingId:
                return; // The page has been loaded again

            case "closed":
                IsConnected = false;
                IsClosed = true;
                break;

            case not "error" when !IsConnected:
                return; // Belongs to the previous question
        }

        MessageReceived?.Invoke(this, message);
    }

    public void Dispose()
    {
        Channel.MessageReceived -= OnChannelMessage;
        Channel.Dispose();
        _site.Remove(this);
        IsConnected = false;
    }
}
