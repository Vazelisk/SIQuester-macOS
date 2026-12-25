using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIPackages.Models;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Export;
using SIQuester.Mac.Services.Media;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.PlatformSpecific;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Utils;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Services;

/// <summary>
/// Implements platform-specific logic of the editor.
/// </summary>
/// <remarks>
/// Shared view models call these methods synchronously (as in WPF), so dialogs are awaited in a nested event loop, see <see cref="SyncRunner" />.
/// </remarks>
internal sealed class MacPlatformManager : PlatformManager, IPlatformService, IDisposable
{
    private const int YesResult = 1;
    private const int NoResult = 0;
    private const int CancelResult = 2;

    private string[]? _fontFamilies;

    /// <summary>
    /// Main application window. All dialogs are shown over it.
    /// </summary>
    internal Window? MainWindow { get; set; }

    /// <summary>
    /// Window that currently owns dialogs: a dialog can be opened over another dialog.
    /// </summary>
    private Window? DialogOwner
    {
        get
        {
            var owner = MainWindow;

            while (owner?.OwnedWindows.LastOrDefault(window => window is { IsVisible: true, IsDialog: true }) is Window dialog)
            {
                owner = dialog;
            }

            return owner;
        }
    }

    /// <summary>
    /// Is the main window blocked by a dialog.
    /// </summary>
    internal bool HasDialog => DialogOwner != MainWindow;

    /// <summary>
    /// Provides a selection inside the text list which is being edited: item index, selection start and selection length.
    /// </summary>
    internal static Func<Tuple<int, int, int>?>? SelectionProvider { get; set; }

    public override string[] FontFamilies => _fontFamilies ??=
    [
        .. FontManager.Current.SystemFonts
            .Select(font => font.Name)
            .Where(name => name.Length > 0 && name[0] != '.')
            .Append(SettingsStorage.DefaultFontFamily)
            .Distinct()
            .Order(StringComparer.CurrentCultureIgnoreCase)
    ];

    public override Tuple<int, int, int>? GetCurrentItemSelectionArea() => SelectionProvider?.Invoke();

    #region File dialogs

    public override string[]? ShowOpenUI() => OpenFiles(
        Resources.OpenPackage,
        true,
        new FilePickerFileType(Resources.SIQuestions) { Patterns = ["*.siq"], AppleUniformTypeIdentifiers = ["io.github.vazelisk.siquester.siq", "public.zip-archive"] });

    public override string[]? ShowMediaOpenUI(string mediaCategory, bool allowAnyFile, bool multiselect = true)
    {
        var types = new List<FilePickerFileType> { CreateMediaFileType(mediaCategory) };

        if (allowAnyFile)
        {
            types.Add(AllFiles);
        }

        return OpenFiles(null, multiselect, [.. types]);
    }

    private static FilePickerFileType AllFiles => new(Resources.AllFiles) { Patterns = ["*"], AppleUniformTypeIdentifiers = ["public.data"] };

    /// <summary>
    /// Creates a file type with extensions recommended for a media category.
    /// </summary>
    internal static FilePickerFileType CreateMediaFileType(string mediaCategory)
    {
        if (!Quality.FileExtensions.TryGetValue(mediaCategory, out var extensions))
        {
            throw new ArgumentException($"Invalid category {mediaCategory}", nameof(mediaCategory));
        }

        var name = mediaCategory switch
        {
            CollectionNames.ImagesStorageName => Resources.Images,
            CollectionNames.AudioStorageName => Resources.Audio,
            CollectionNames.VideoStorageName => Resources.Video,
            CollectionNames.HtmlStorageName => ViewModel.Properties.Resources.HtmlFiles,
            _ => throw new ArgumentException($"Invalid category {mediaCategory}", nameof(mediaCategory))
        };

        return new FilePickerFileType($"{name} ({string.Join(", ", extensions.Select(extension => $"*{extension}"))})")
        {
            Patterns = [.. extensions.Select(extension => $"*{extension}")]
        };
    }

    private string[]? OpenFiles(string? title, bool multiselect, params FilePickerFileType[] types)
    {
        var owner = DialogOwner;

        if (owner == null)
        {
            return null;
        }

        var files = SyncRunner.Run(() => owner.StorageProvider.SelectFilesAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = multiselect,
            FileTypeFilter = types,
        }), []);

        var paths = files.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray();
        return paths.Length > 0 ? paths : null;
    }

    public override bool ShowSaveUI(string? title, string defaultExtension, Dictionary<string, string>? filter, [NotNullWhen(true)] ref string? filename)
    {
        // The shared code saves tables to XPS. This format exists only in Windows, so PDF is created here
        if (defaultExtension == "xps")
        {
            defaultExtension = "pdf";
            filter = new Dictionary<string, string> { [PackageExporter.PdfFilesTitle] = defaultExtension };
        }

        var selected = SaveFile(title, defaultExtension, filter, filename);

        if (selected == null)
        {
            return false;
        }

        filename = selected;
        return true;
    }

    private string? SaveFile(string? title, string? defaultExtension, Dictionary<string, string>? filter, string? suggestedName)
    {
        var owner = DialogOwner;

        if (owner == null)
        {
            return null;
        }

        // Characters that are not allowed in file names on macOS or on Windows (packages are often shared between platforms)
        var name = string.IsNullOrEmpty(suggestedName)
            ? null
            : string.Concat(Path.GetFileName(suggestedName.Replace('/', '-').Replace('\\', '-')).Select(c => c < ' ' || "<>:\"|?*".Contains(c) ? '-' : c)).Trim();

        var types = filter?
            .Select(item => new FilePickerFileType(item.Key) { Patterns = [$"*.{item.Value}"] })
            .ToArray();

        var file = SyncRunner.Run(() => owner.StorageProvider.SelectNewFileAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = name,
            DefaultExtension = string.IsNullOrEmpty(defaultExtension) ? null : defaultExtension,
            FileTypeChoices = types,
            ShowOverwritePrompt = true,
        }));

        var path = file?.TryGetLocalPath();

        if (path == null)
        {
            return null;
        }

        return Path.HasExtension(path) || string.IsNullOrEmpty(defaultExtension) ? path : $"{path}.{defaultExtension}";
    }

    public override bool ShowExportUI(
        string title,
        Dictionary<string, string> filter,
        [NotNullWhen(true)] ref string? filename,
        ref int filterIndex,
        out Encoding encoding,
        out bool start)
    {
        encoding = Encoding.UTF8;
        start = false;

        var options = SyncRunner.Run(() => ExportOptionsDialog.ShowAsync(DialogOwner, title, filter));

        if (options == null)
        {
            return false;
        }

        var (extension, format) = (options.Extension, options.FormatName);
        var path = SaveFile(title, extension, new Dictionary<string, string> { [format] = extension }, filename);

        if (path == null)
        {
            return false;
        }

        filename = path;
        filterIndex = options.FormatIndex + 1; // Numbering starts from 1 in the shared code
        encoding = options.Encoding;
        start = options.OpenAfterSaving;
        return true;
    }

    public override string? ShowImportUI(string fileExtension, string fileFilter)
    {
        // Filter format is "Name|*.ext"
        var name = fileFilter.Split('|')[0];
        return OpenFiles(null, false, new FilePickerFileType(name) { Patterns = [$"*.{fileExtension}"] }, AllFiles)?.FirstOrDefault();
    }

    public override string? SelectSearchFolder() => SelectFolder(Resources.SelectSearchFolder);

    /// <summary>
    /// Asks user for a folder.
    /// </summary>
    internal string? SelectFolder(string title)
    {
        var owner = DialogOwner;

        if (owner == null)
        {
            return null;
        }

        return SyncRunner.Run(() => owner.StorageProvider.SelectFolderAsync(title));
    }

    #endregion

    #region Media

    public override IMedia PrepareMedia(IMedia media, string type)
    {
        if (media.GetStream == null) // This is an external link
        {
            return media;
        }

        // Unpacked files are remembered and deleted by the storage that has requested them
        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName);
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + Path.GetExtension(media.Uri));
        var content = media.GetStream();

        try
        {
            using var stream = content.Stream;
            using var file = File.Create(path);
            stream.CopyTo(file);
        }
        catch
        {
            // A damaged file is requested every time when it must be shown. Its parts would take the disk space
            File.Delete(path);
            throw;
        }

        return new ViewModel.Model.Media(path, media.StreamLength);
    }

    public override string CompressImage(string imageUri) => ImageCompressor.Compress(imageUri);

    #endregion

    #region Messages

    /// <summary>
    /// Answers questions instead of the user in automated tests: gets message, its kind and buttons, returns a result of one of them.
    /// </summary>
    internal static Func<string, MessageKind, IReadOnlyList<DialogButton>, int>? MessageHandler { get; set; }

    private int ShowMessage(string message, MessageKind kind, params DialogButton[] buttons)
    {
        FileLog.Write("Message", kind.ToString(), message);

        if (MessageHandler != null)
        {
            return MessageHandler(message, kind, buttons);
        }

        return SyncRunner.Run(() => MessageDialog.ShowAsync(DialogOwner, message, kind, buttons));
    }

    private void Notify(string message, MessageKind kind)
    {
        // Errors can come from background threads: they must not wait for the user
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Notify(message, kind));
            return;
        }

        ShowMessage(message, kind, new DialogButton("OK", YesResult, true, true));
    }

    public override void ShowErrorMessage(string message) => Notify(message, MessageKind.Error);

    public override void ShowExclamationMessage(string message) => Notify(message, MessageKind.Warning);

    public override void Inform(string message, bool exclamation = false) =>
        Notify(message, exclamation ? MessageKind.Warning : MessageKind.Information);

    public override void ShowSelectOptionDialog(string message, params UserOption[] options)
    {
        // The first option is the main one. Its button is the rightmost one, as in all other dialogs
        var buttons = options
            .Select((option, index) => new DialogButton(option.Title, index, index == 0, index == options.Length - 1, option.Description))
            .Reverse()
            .ToArray();

        var result = ShowMessage(message, MessageKind.Warning, buttons);

        if (result >= 0 && result < options.Length)
        {
            options[result].Callback();
        }
    }

    private static DialogButton[] YesNoButtons =>
    [
        new DialogButton(Loc.T("Нет", "No"), NoResult, false, true),
        new DialogButton(Loc.T("Да", "Yes"), YesResult, true)
    ];

    public override bool Confirm(string message) => ShowMessage(message, MessageKind.Question, YesNoButtons) == YesResult;

    public override bool ConfirmExclamationWithWindow(string message) => ShowMessage(message, MessageKind.Warning, YesNoButtons) == YesResult;

    public override bool? ConfirmWithCancel(string message)
    {
        var result = ShowMessage(
            message,
            MessageKind.Question,
            new DialogButton(Loc.T("Отмена", "Cancel"), CancelResult, false, true),
            new DialogButton(Loc.T("Нет", "No"), NoResult),
            new DialogButton(Loc.T("Да", "Yes"), YesResult, true));

        return result switch
        {
            YesResult => true,
            NoResult => false,
            _ => null
        };
    }

    public override string? AskText(string title, bool multiline = false) => SyncRunner.Run(() => InputDialog.ShowAsync(DialogOwner, title, multiline));

    public override IEnumerable<string>? AskTags(ItemsViewModel<string> tags) => SyncRunner.Run(() => SelectTagsDialog.ShowAsync(DialogOwner, new SelectTagsViewModel(tags)));

    public override IDisposable ShowProgressDialog()
    {
        var window = Dispatcher.UIThread.Invoke(() =>
        {
            var progress = new ProgressWindow();
            var owner = DialogOwner;

            if (owner is { IsVisible: true })
            {
                _ = progress.ShowDialog(owner);
            }
            else
            {
                progress.Show();
            }

            return progress;
        });

        return new Disposable(() => Dispatcher.UIThread.Post(window.Complete));
    }

    #endregion

    #region Export

    public override void CreatePreview(SIDocument document)
    {
        string? fileName = document.Package.Name;

        if (ShowSaveUI(null, "png", new Dictionary<string, string> { [Resources.Images] = "png" }, ref fileName))
        {
            PackagePreviewRenderer.Render(document, fileName);
        }
    }

    public override IFlowDocumentWrapper BuildDocument(SIDocument doc, ExportFormats format) => QuestionTextBuilder.Build(doc, format);

    public override void ExportTable(SIDocument doc, string filename) => TableExporter.Export(doc, filename);

    #endregion

    /// <summary>
    /// Opens the guide for this version.
    /// </summary>
    public override void ShowHelp() => OpenContentFile(Path.Combine("Help", Loc.T("ru.html", "en.html")));

    /// <summary>
    /// Opens the guide for the original Windows application: it describes the package format and the game in more detail.
    /// </summary>
    internal void ShowOriginalHelp() => OpenContentFile(Resources.HelpFile);

    private void OpenContentFile(string name)
    {
        try
        {
            Browser.Open(Path.Combine(AppFolders.ContentFolder, name));
        }
        catch (Exception exc)
        {
            ShowErrorMessage(exc.GetDescription());
        }
    }

    public override void AddToRecentCategory(string fileName)
    {
        // Recent files are shown on the start page and in the application menu
    }

    public override void Exit() => MainWindow?.Close();

    public override void CopyInfo(object info) => MacClipboardService.SetText(JsonSerializer.Serialize(info));

    public override Dictionary<string, JsonElement>? PasteInfo()
    {
        var text = MacClipboardService.TryGetText();

        try
        {
            return string.IsNullOrEmpty(text) ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(text);
        }
        catch (JsonException exc)
        {
            // Any other text can be in the clipboard
            throw new InvalidDataException(string.Format(Loc.T("В буфере обмена нет данных пакета. Сначала нажмите «{0}» в другом пакете", "There is no package data in the clipboard. First press \"{0}\" in another package"), Resources.CopyInfo), exc);
        }
    }

    /// <summary>
    /// Deletes temporary files. Must be called when all documents are closed.
    /// </summary>
    public void Dispose()
    {
        try
        {
            RunningCopies.Unregister(AutoSaveStorage.DeleteTempFiles);
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(MacPlatformManager), exc.Message);
        }
    }

    private sealed class Disposable(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}
