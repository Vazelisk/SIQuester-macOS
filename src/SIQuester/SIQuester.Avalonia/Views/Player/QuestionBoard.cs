using Avalonia.Controls;
using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using Utils;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Shows questions on one of two boards: on the original page of the game in the system web view or on a simple board which needs no browser.
/// </summary>
/// <remarks>
/// The page can also be opened in an external browser, e.g. on the second screen. It is not closed when the next question is selected.
/// All boards are controlled by <see cref="QuestionPlayer" />.
/// </remarks>
internal sealed class QuestionBoard : Panel
{
    /// <summary>
    /// The simple board is used if the web view does not respond during this time.
    /// </summary>
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// The board selected by the user is used for all questions.
    /// </summary>
    private static bool _isSimplePreferred;

    private QuestionPlayer? _player;
    private PlayerSite? _site;
    private PlayerPage? _page;
    private PlayerPage? _browserPage;
    private PlayerWebView? _webView;
    private QuestionTable? _table;
    private IDisposable? _connectionTimer;

    /// <summary>
    /// Can the original page be shown in an external browser.
    /// </summary>
    public static bool HasPage => PlayerSite.IsAvailable;

    /// <summary>
    /// Can the original page be shown in the application.
    /// </summary>
    public static bool HasWebView => PlayerWebView.IsSupported && PlayerSite.IsAvailable;

    /// <summary>
    /// Is the simple board shown.
    /// </summary>
    public bool IsSimple => _table != null;

    /// <summary>
    /// Tells why the original page is not shown.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Raised when another board is shown.
    /// </summary>
    public event Action? BoardChanged;

    /// <summary>
    /// Raised when a key is pressed on a page. Web views do not pass keys to the application. Contains the key and its code.
    /// </summary>
    public event Action<string?, string?>? KeyPressed;

    /// <summary>
    /// Shows the question from the beginning.
    /// </summary>
    public void Open(QuestionPlayer player)
    {
        Detach();

        _player = player;
        _player.MessageSent += OnPlayerMessage;
        _player.PropertyChanged += OnPlayerPropertyChanged;
        Error = null;

        if (_browserPage is { IsClosed: false } && !TryReload(_browserPage))
        {
            CloseBrowserPage();
        }

        // Two pages must not sound together
        if (HasWebView && !_isSimplePreferred && _browserPage is not { IsClosed: false })
        {
            ShowPage();
        }
        else
        {
            ShowTable();
        }
    }

    /// <summary>
    /// Closes all boards and stops the local site.
    /// </summary>
    public void Close()
    {
        Detach();
        CloseBoards();

        _site?.Dispose();
        _site = null;
        _browserPage = null;
    }

    private void Detach()
    {
        if (_player != null)
        {
            _player.MessageSent -= OnPlayerMessage;
            _player.PropertyChanged -= OnPlayerPropertyChanged;
            _player = null;
        }
    }

    /// <summary>
    /// Shows the board selected by the user.
    /// </summary>
    public void Select(bool isSimple)
    {
        _isSimplePreferred = isSimple;
        Error = null;

        if (isSimple)
        {
            ShowTable();
            return;
        }

        CloseBrowserPage(); // Two pages must not sound together
        ShowPage();
    }

    /// <summary>
    /// Shows the question in an external browser.
    /// </summary>
    public void ShowInBrowser()
    {
        if (_player == null)
        {
            return;
        }

        if (_webView != null)
        {
            ShowTable(); // The simple board has no sound
        }

        CloseBrowserPage();
        _browserPage = CreatePage(_player);
        UpdateMediaSupport();
        Browser.Open(_browserPage.Address.AbsoluteUri);
    }

    #region Boards

    private void CloseBoards()
    {
        _connectionTimer?.Dispose();
        _connectionTimer = null;

        _webView?.Close();
        _webView = null;
        _page?.Dispose();
        _page = null;
        _table = null;

        Children.Clear();
    }

    private void ShowTable()
    {
        if (_player == null)
        {
            return;
        }

        CloseBoards();

        _table = new QuestionTable(_player.Media);
        Children.Add(_table);
        UpdateMediaSupport();

        if (_player.StepIndex < 0)
        {
            _player.Start();
        }
        else
        {
            foreach (var message in _player.GetState())
            {
                _table.Apply(message);
            }
        }

        BoardChanged?.Invoke();
    }

    private void ShowPage()
    {
        if (_player == null)
        {
            return;
        }

        if (_page != null ? !TryReload(_page) : !TryOpenPage())
        {
            OnPageFailed();
            return;
        }

        // The playback starts when the page tells that it is ready
        _connectionTimer?.Dispose();
        _connectionTimer = DispatcherTimer.RunOnce(OnConnectionTimeout, ConnectionTimeout);
        UpdateMediaSupport();
        BoardChanged?.Invoke();
    }

    private bool TryOpenPage()
    {
        CloseBoards();

        try
        {
            _page = CreatePage(_player!);
        }
        catch (Exception exc) when (IsSiteError(exc))
        {
            FileLog.Write("Error", nameof(QuestionBoard), exc.ToString());
            return false;
        }

        _webView = new PlayerWebView(_site!);
        Children.Add(_webView);
        return _webView.TryOpen(_page.Address);
    }

    private void OnConnectionTimeout()
    {
        if (_page is { IsConnected: false })
        {
            FileLog.Write("Warning", nameof(QuestionBoard), "The player page does not respond");
            OnPageFailed();
        }
    }

    private void OnPageFailed()
    {
        // The user must not wait again for every question
        _isSimplePreferred = true;
        Error = Loc.T("Не удалось открыть игровой стол, показан простой вид", "The game board cannot be opened, the simple view is shown");
        ShowTable();
    }

    private void OnPlayerMessage(string message)
    {
        _table?.Apply(message);
        _site?.Send(message);
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuestionPlayer.StepIndex) && _player != null && _player.StepIndex + 1 < _player.Steps.Count)
        {
            _table?.Preload(_player.Steps[_player.StepIndex + 1]);
        }
    }

    #endregion

    #region Pages

    private PlayerPage CreatePage(QuestionPlayer player)
    {
        _site ??= new PlayerSite();

        var page = _site.CreatePage(player.Media);
        page.MessageReceived += OnPageMessage;
        return page;
    }

    /// <summary>
    /// Shows another question on the page.
    /// </summary>
    private bool TryReload(PlayerPage page)
    {
        try
        {
            page.Reload(_player!.Media);
            return true;
        }
        catch (Exception exc) when (IsSiteError(exc))
        {
            FileLog.Write("Error", nameof(QuestionBoard), exc.ToString());
            return false;
        }
    }

    private static bool IsSiteError(Exception exc) => exc is IOException or UnauthorizedAccessException or SocketException;

    private void CloseBrowserPage()
    {
        _browserPage?.Dispose();
        _browserPage = null;
    }

    /// <summary>
    /// Pages play audio and video themselves and tell when they are finished.
    /// </summary>
    private void UpdateMediaSupport()
    {
        if (_player != null)
        {
            _player.CanPlayMedia = _webView != null || _browserPage is { IsConnected: true };
        }
    }

    private void OnPageMessage(PlayerPage page, PlayerPageMessage message)
    {
        if (_player == null)
        {
            return;
        }

        switch (message.Type)
        {
            case "ready":
                FileLog.Write("Information", nameof(QuestionBoard), $"The player page is ready: {message.Width}x{message.Height}, {message.UserAgent}");
                OnPageReady(page, _player);
                break;

            case "closed":
                UpdateMediaSupport();
                break;

            case "keyPressed":
                KeyPressed?.Invoke(message.Key, message.Code);
                break;

            case "mediaOpened":
                _player.OnMediaOpened(message.Kind, TimeSpan.FromSeconds(message.Duration));
                break;

            case "mediaEnded":
                _player.OnMediaEnded(message.Kind);
                break;

            case "mediaFailed":
                _player.OnMediaFailed(GetMediaError(message.Kind, _player.Step));
                break;

            case "error":
                FileLog.Write("Warning", nameof(QuestionBoard), $"Player page error: {message.Message}");
                break;
        }
    }

    private void OnPageReady(PlayerPage page, QuestionPlayer player)
    {
        page.Restore([PlayerMessages.Language(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName), .. player.GetState()]);
        UpdateMediaSupport();

        if (player.StepIndex < 0)
        {
            player.Start();
        }
    }

    private static string GetMediaError(string? kind, PlayStep? step) => kind switch
    {
        ContentTypes.Audio when step?.Items.Any(item => item.Value.EndsWith(".opus", StringComparison.OrdinalIgnoreCase)) == true => Loc.T(
            "Не удалось воспроизвести звук. Формат OPUS поддерживается начиная с macOS 15.4. В игре файл будет работать",
            "The sound cannot be played. OPUS format is supported since macOS 15.4. The file will work in the game"),
        ContentTypes.Audio => Loc.T("Не удалось воспроизвести звук: формат файла не поддерживается", "The sound cannot be played: unsupported format"),
        ContentTypes.Video => Loc.T("Не удалось воспроизвести видео: формат файла не поддерживается", "The video cannot be played: unsupported format"),
        _ => Loc.T("Не удалось показать изображение", "The image cannot be shown")
    };

    #endregion
}
