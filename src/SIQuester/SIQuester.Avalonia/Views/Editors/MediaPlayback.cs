using SIPackages.Core;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.PlatformSpecific;
using Utils;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Opens the player for package audio and video.
/// </summary>
internal static class MediaPlayback
{
    private static MediaPlayerWindow? _window;

    /// <summary>
    /// Opens files and links in external applications. Replaced in tests.
    /// </summary>
    internal static Action<string> ExternalOpener { get; set; } = Browser.Open;

    /// <summary>
    /// Currently opened player.
    /// </summary>
    internal static MediaPlayerWindow? Window => _window;

    /// <summary>
    /// Plays a sound or a video of a question.
    /// </summary>
    public static void Play(ContentItemViewModel item) =>
        Open(item, media => Play(media, item.Model.Value, item.Model.Type == ContentTypes.Video));

    /// <summary>
    /// Opens an HTML page of a question in a browser.
    /// </summary>
    public static void OpenInBrowser(ContentItemViewModel item) => Open(item, media => OpenExternally(media, item.Model.Value));

    /// <summary>
    /// Prepares media of the item, which takes some time for big files, and opens it.
    /// </summary>
    private static async void Open(ContentItemViewModel item, Action<IMedia> open)
    {
        try
        {
            if (ContentOperations.FindMedia(item) is not { } owner)
            {
                return;
            }

            if (await owner.LoadMediaAsync() is { } media)
            {
                open(media);
            }
            else if (owner.ErrorMessage is { } error)
            {
                PlatformManager.Instance.ShowExclamationMessage(error);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Plays the file. The previous player is closed: only one file sounds at a time.
    /// </summary>
    /// <param name="media">File or external link.</param>
    /// <param name="title">File name shown to the user.</param>
    /// <param name="isVideo">Is it a video.</param>
    public static void Play(IMedia media, string title, bool isVideo)
    {
        try
        {
            Stop();

            var window = _window = new MediaPlayerWindow(
                new MediaPlayerSession(media.Uri, isVideo),
                title,
                isVideo,
                () => OpenExternally(media, title));

            window.Closed += (_, _) =>
            {
                if (_window == window)
                {
                    _window = null;
                }
            };

            EditorUi.ShowOver(window, App.Current?.MainWindow);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Closes the player.
    /// </summary>
    public static void Stop()
    {
        _window?.Close();
        _window = null;
    }

    /// <summary>
    /// Opens the file in the default system application.
    /// </summary>
    public static void OpenExternally(IMedia media, string title) => ExternalOpener(GetNamedFile(media, title));

    /// <summary>
    /// Unpacked files have generated names, so a copy with the original name is created for other applications.
    /// </summary>
    private static string GetNamedFile(IMedia media, string title)
    {
        if (!File.Exists(media.Uri))
        {
            return media.Uri;
        }

        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, Path.GetFileName(title));
        File.Copy(media.Uri, path);
        return path;
    }
}
