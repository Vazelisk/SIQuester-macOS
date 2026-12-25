using SIPackages;
using SIQuester.Mac.Services;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.PlatformSpecific;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Answers file and text dialogs in tests: system dialogs are not available on the headless platform. Everything else is done by the application.
/// </summary>
internal sealed class TestDialogs : PlatformManager, IDisposable
{
    private readonly MacPlatformManager _manager;

    /// <summary>
    /// Files selected by the user, null when the dialog is cancelled.
    /// </summary>
    public string[]? OpenedFiles { get; set; }

    /// <summary>
    /// Path selected for saving, null when the dialog is cancelled.
    /// </summary>
    public string? SavedFile { get; set; }

    /// <summary>
    /// Text entered by the user, null when the dialog is cancelled.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// File name suggested in the last saving dialog.
    /// </summary>
    public string? SuggestedName { get; private set; }

    /// <summary>
    /// Could several files be selected in the last dialog.
    /// </summary>
    public bool IsMultiselect { get; private set; }

    public TestDialogs(MacPlatformManager manager) => _manager = manager;

    public void Dispose() => Instance = _manager;

    public override string[] FontFamilies => _manager.FontFamilies;

    public override string[]? ShowMediaOpenUI(string mediaCategory, bool allowAnyFile, bool multiselect = true)
    {
        IsMultiselect = multiselect;
        return OpenedFiles;
    }

    public override bool ShowSaveUI(string? title, string defaultExtension, Dictionary<string, string>? filter, [NotNullWhen(true)] ref string? filename)
    {
        SuggestedName = filename;
        filename = SavedFile ?? filename;
        return SavedFile != null;
    }

    public override string? AskText(string title, bool multiline = false) => Text;

    public override Tuple<int, int, int>? GetCurrentItemSelectionArea() => _manager.GetCurrentItemSelectionArea();

    public override void CreatePreview(SIDocument document) => _manager.CreatePreview(document);

    public override string[]? ShowOpenUI() => OpenedFiles;

    public override bool ShowExportUI(string title, Dictionary<string, string> filter, [NotNullWhen(true)] ref string? filename, ref int filterIndex, out Encoding encoding, out bool start) =>
        _manager.ShowExportUI(title, filter, ref filename, ref filterIndex, out encoding, out start);

    public override string? ShowImportUI(string fileExtension, string fileFilter) => OpenedFiles?.FirstOrDefault();

    public override string? SelectSearchFolder() => OpenedFiles?.FirstOrDefault();

    public override IMedia PrepareMedia(IMedia media, string type) => _manager.PrepareMedia(media, type);

    public override IEnumerable<string>? AskTags(ItemsViewModel<string> tags) => _manager.AskTags(tags);

    public override IFlowDocumentWrapper BuildDocument(SIDocument doc, ExportFormats format) => _manager.BuildDocument(doc, format);

    public override void ExportTable(SIDocument doc, string filename) => _manager.ExportTable(doc, filename);

    public override void ShowHelp() => _manager.ShowHelp();

    public override void AddToRecentCategory(string fileName) => _manager.AddToRecentCategory(fileName);

    public override void ShowErrorMessage(string message) => _manager.ShowErrorMessage(message);

    public override void ShowExclamationMessage(string message) => _manager.ShowExclamationMessage(message);

    public override void ShowSelectOptionDialog(string message, params UserOption[] options) => _manager.ShowSelectOptionDialog(message, options);

    public override void Inform(string message, bool exclamation = false) => _manager.Inform(message, exclamation);

    public override bool Confirm(string message) => _manager.Confirm(message);

    public override bool? ConfirmWithCancel(string message) => _manager.ConfirmWithCancel(message);

    public override bool ConfirmExclamationWithWindow(string message) => _manager.ConfirmExclamationWithWindow(message);

    public override void Exit() => _manager.Exit();

    public override string CompressImage(string imageUri) => _manager.CompressImage(imageUri);

    public override void CopyInfo(object info) => _manager.CopyInfo(info);

    public override Dictionary<string, JsonElement>? PasteInfo() => _manager.PasteInfo();

    public override IDisposable ShowProgressDialog() => _manager.ShowProgressDialog();
}
