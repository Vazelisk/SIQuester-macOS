using SIPackages;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.Properties;
using SIQuester.ViewModel.Tests.Mocks;
using System.Diagnostics.CodeAnalysis;

namespace SIQuester.ViewModel.Tests.Helpers;

/// <summary>
/// Plays the role of the user: answers questions and remembers messages. Files of packages are unpacked to the temporary folder as in the application.
/// </summary>
internal sealed class UserPlatformManager : PlatformManagerMock
{
    /// <summary>
    /// All messages shown to the user.
    /// </summary>
    public List<string> Messages { get; } = [];

    /// <summary>
    /// Answer to questions with buttons "Yes", "No" and "Cancel".
    /// </summary>
    public bool? Answer { get; set; } = true;

    /// <summary>
    /// Title of the option which is chosen by the user. By default, it is the last one: it cancels the operation.
    /// </summary>
    public string? Option { get; set; }

    /// <summary>
    /// File selected in the saving dialog. Null cancels the dialog.
    /// </summary>
    public string? SaveFileName { get; set; }

    /// <summary>
    /// Text entered by the user.
    /// </summary>
    public string? Text { get; set; }

    public override string? AskText(string title, bool multiline = false) => Text;

    public override bool ShowSaveUI(string? title, string defaultExtension, Dictionary<string, string>? filter, [NotNullWhen(true)] ref string? filename)
    {
        filename = SaveFileName;
        return filename != null;
    }

    public override void ShowErrorMessage(string message) => AddMessage(message);

    public override void ShowExclamationMessage(string message) => AddMessage(message);

    public override void Inform(string message, bool exclamation = false) => AddMessage(message);

    /// <summary>
    /// Is called when a question is shown: the application continues to work meanwhile.
    /// </summary>
    public Action? Asked { get; set; }

    public override bool? ConfirmWithCancel(string message)
    {
        AddMessage(message);
        Asked?.Invoke();
        return Answer;
    }

    public override void ShowSelectOptionDialog(string message, params UserOption[] options)
    {
        AddMessage(message);

        // Restoring after a crash is a question with the answers "Yes", "No" and "Cancel" too
        var title = options[0].Title != Resources.Restore ? Option : Answer switch
        {
            true => Resources.Restore,
            false => Resources.DeleteUnsavedWork,
            null => Resources.AskLater
        };

        (options.FirstOrDefault(option => option.Title == title) ?? options[^1]).Callback();
    }

    private void AddMessage(string message)
    {
        lock (Messages)
        {
            Messages.Add(message);
        }
    }

    public override IMedia PrepareMedia(IMedia media, string type)
    {
        if (media.GetStream == null)
        {
            return media;
        }

        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName);
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + Path.GetExtension(media.Uri));
        using var source = media.GetStream().Stream;
        using var target = File.Create(path);
        source.CopyTo(target);

        return new Media(path, media.StreamLength);
    }
}
