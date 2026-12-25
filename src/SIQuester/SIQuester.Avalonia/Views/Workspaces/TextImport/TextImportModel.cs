using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.PlatformSpecific;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Turns a text into a package: the text is divided into questions, then every question is read by templates.
/// </summary>
/// <remarks>
/// The view model of the original editor provides the tab, the file and its encoding. Reading is implemented here: the original one
/// blocks threads while the user is thinking, cannot return to the previous step and does not recover after an error of auto-detection.
/// </remarks>
public sealed class TextImportModel : ModelViewBase
{
    private readonly ImportTextViewModel _viewModel;
    private readonly MainViewModel _main;
    private readonly IDocumentViewModelFactory _documentFactory;

    private bool _isReading;
    private bool _isFinished;

    internal TextImportModel(ImportTextViewModel viewModel, MainViewModel main, IDocumentViewModelFactory documentFactory)
    {
        _viewModel = viewModel;
        _main = main;
        _documentFactory = documentFactory;

        Source = new SourceTextModel(viewModel);
        Source.FileLoaded += () => IsReading = false;
        Source.Divided += Open;

        Reading.Returned += ReturnToText;
        Reading.Finished += Finish;

        viewModel.Closed += ViewModel_Closed;
    }

    /// <summary>
    /// The first step: the text.
    /// </summary>
    public SourceTextModel Source { get; }

    /// <summary>
    /// The second step: templates.
    /// </summary>
    public ReadingModel Reading { get; } = new();

    /// <summary>
    /// Is the second step active.
    /// </summary>
    public bool IsReading
    {
        get => _isReading;
        private set
        {
            if (_isReading != value)
            {
                _isReading = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Replaces the text with the content of the file.
    /// </summary>
    internal void OpenFile(string path) => Source.OpenFile(path, _isReading ? Reading.GetText() : Source.Text);

    private void Open(SplitResult split)
    {
        Reading.Open(split);
        IsReading = true;
    }

    private void ReturnToText()
    {
        Source.Text = Reading.GetText();
        IsReading = false;
    }

    private void Finish()
    {
        try
        {
            var document = CreateDocument();
            TemplateStorage.Save(Reading.Templates.GetTemplates());

            _isFinished = true;
            _main.DocList.Add(document);
            _viewModel.Close.Execute(null);

            PlatformManager.Instance.Inform(DescribeResult(document.Document.Package));
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private QDocument CreateDocument()
    {
        var settings = AppSettings.Default;
        var name = string.IsNullOrEmpty(Source.FileName) ? Resources.Untitled : Path.GetFileNameWithoutExtension(Source.FileName);
        var document = SIDocument.Create(name, Resources.Empty);

        document.Package.Language = settings.Language ?? "";
        document.Package.HasQualityControl = settings.UseQualityControl;
        Reading.Fill(document.Package);

        var result = _documentFactory.CreateViewModelFor(document);
        result.Changed = true;
        return result;
    }

    private string DescribeResult(Package package)
    {
        var themes = package.Rounds.SelectMany(round => round.Themes).ToArray();

        return string.Concat(
            Loc.T("Импорт завершён", "The import is finished"),
            $": {CountText.Rounds(package.Rounds.Count)}, {CountText.Themes(themes.Length)}, {CountText.Questions(themes.Sum(theme => theme.Questions.Count))}.",
            package.Info.Comments.Text.Length > 0
                ? Loc.T("\nНачало текста помещено в комментарии к пакету.", "\nThe beginning of the text has been added to comments of the package.")
                : "",
            Reading.SkippedCount > 0
                ? Loc.T("\nПропущенные фрагменты помещены в комментарии.", "\nSkipped fragments have been added to comments.")
                : "");
    }

    /// <summary>
    /// Offers to keep what has been read when the user closes the tab in the middle of the repair.
    /// </summary>
    private void ViewModel_Closed(WorkspaceViewModel viewModel)
    {
        viewModel.Closed -= ViewModel_Closed;
        var count = Reading.Fragments.Count(item => item is { IsRead: true, IsHeader: false, IsAnswer: false });

        if (_isFinished || !_isReading || !Reading.IsRepairing || count == 0)
        {
            return;
        }

        var question = $"{Loc.T("Импорт не завершён. Распознано", "The import is not finished. Recognized")}: {CountText.Questions(count)}. "
            + Loc.T(
                "Открыть их как новый пакет? Остальной текст попадёт в комментарии к темам",
                "Open them as a new package? The rest of the text will be added to comments of themes");

        if (PlatformManager.Instance.ConfirmExclamationWithWindow(question))
        {
            _main.DocList.Add(CreateDocument());
        }
    }

    protected override void Dispose(bool disposing)
    {
        // The question about unfinished import is asked after the page is closed, so the handler of closing stays
        Source.Dispose();
        Reading.Dispose();
        base.Dispose(disposing);
    }
}
