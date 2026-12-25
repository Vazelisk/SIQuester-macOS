using Avalonia.Platform.Storage;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Answers system dialogs of wizards: they are not available in tests.
/// </summary>
internal sealed class FakeWizardDialogs : IWizardDialogs, IDisposable
{
    private readonly IWizardDialogs _previous = PackageWizards.Dialogs;

    public string? Folder { get; set; }

    public IReadOnlyList<string> Files { get; set; } = [];

    public string? SavePath { get; set; }

    public string? ClipboardText { get; set; }

    public IReadOnlyList<string> ClipboardFiles { get; set; } = [];

    public FakeWizardDialogs()
    {
        PackageWizards.Dialogs = this;
        MediaWizardState.Last = null;
    }

    public Task<string?> SelectFolderAsync(string title) => Task.FromResult(Folder);

    public Task<IReadOnlyList<string>> SelectFilesAsync(string title, bool allowMultiple, params IReadOnlyList<FilePickerFileType> types) => Task.FromResult(Files);

    public string? SelectFileToSave(string title, string name, string extension, string typeName) => SavePath;

    public Task<string?> GetClipboardTextAsync() => Task.FromResult(ClipboardText);

    public Task<IReadOnlyList<string>> GetClipboardFilesAsync() => Task.FromResult(ClipboardFiles);

    public void Dispose()
    {
        PackageWizards.Dialogs = _previous;
        MediaWizardState.Last = null;
    }
}
