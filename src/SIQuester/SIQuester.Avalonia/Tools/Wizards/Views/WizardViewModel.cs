using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.PlatformSpecific;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Services used by wizards.
/// </summary>
/// <param name="Main">Main view model.</param>
/// <param name="DocumentFactory">Creates documents.</param>
/// <param name="Dialogs">System dialogs.</param>
/// <param name="Document">Document which is active at the moment of opening.</param>
internal sealed record WizardContext(MainViewModel Main, IDocumentViewModelFactory DocumentFactory, IWizardDialogs Dialogs, QDocument? Document);

/// <summary>
/// Base class of wizards which create packages: keeps the draft up to date and creates a document from it.
/// </summary>
internal abstract class WizardViewModel : WorkspaceViewModel
{
    /// <summary>
    /// The preview is not updated after every pressed key.
    /// </summary>
    private const int UpdateDelay = 200;

    private readonly DispatcherTimer _updateTimer = new();

    /// <summary>
    /// Changes made before this time are considered to be parts of one long change.
    /// </summary>
    private long _changeEnd;

    private readonly WizardContext _context;
    private readonly HashSet<WizardOptions> _groups = [];

    private StructureViewModel _structure = new(AppSettings.Default.QuestionBase);
    private PackageInfoViewModel _info = new();
    private PictureOptionsViewModel _pictures = new();
    private CancellationTokenSource? _cancellation;
    private bool _isBusy;
    private string _busyText = "";
    private string _targetHint = "";
    private double _progress;

    protected IWizardDialogs Dialogs => _context.Dialogs;

    /// <summary>
    /// Opened documents.
    /// </summary>
    protected IEnumerable<QDocument> Documents => _context.Main.DocList.OfType<QDocument>();

    public StructureViewModel Structure
    {
        get => _structure;
        protected set => SetGroup(ref _structure, value);
    }

    /// <summary>
    /// Description of the new package.
    /// </summary>
    public PackageInfoViewModel Info
    {
        get => _info;
        protected set => SetGroup(ref _info, value);
    }

    /// <summary>
    /// Reduction of pictures.
    /// </summary>
    public PictureOptionsViewModel Pictures
    {
        get => _pictures;
        protected set => SetGroup(ref _pictures, value);
    }

    public TargetViewModel Target { get; }

    public PreviewViewModel Preview { get; }

    /// <summary>
    /// Are limits of file size and format strict for the selected target.
    /// </summary>
    protected bool IsQualityRequired => Target.IsNew ? Info.HasQualityControl : Target.Document?.Package.HasQualityControl == true;

    /// <summary>
    /// Package which will be created.
    /// </summary>
    public PackageDraft Draft { get; private set; } = PackageDraft.Empty;

    /// <summary>
    /// Is there anything entered by the user that has not become a package yet.
    /// </summary>
    public virtual bool HasUnfinishedWork => Draft.Rounds.Count > 0;

    /// <summary>
    /// Creates a package or adds questions to the document.
    /// </summary>
    public AsyncCommand Create { get; }

    /// <summary>
    /// Stops the current operation.
    /// </summary>
    public SimpleCommand Cancel { get; }

    /// <summary>
    /// Advice about the place of the result.
    /// </summary>
    public string TargetHint
    {
        get => _targetHint;
        protected set => Set(ref _targetHint, value);
    }

    /// <summary>
    /// Text of the button which finishes the wizard.
    /// </summary>
    public string CreateTitle => Target.Selected.Placement switch
    {
        null => Loc.T("Создать пакет", "Create package"),
        DraftPlacement.Replace => Loc.T("Заменить", "Replace"),
        _ => Loc.T("Добавить в пакет", "Add to package")
    };

    #region Long operations

    /// <summary>
    /// Is a long operation being executed.
    /// </summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                UpdateCommands();
            }
        }
    }

    public string BusyText
    {
        get => _busyText;
        private set => Set(ref _busyText, value);
    }

    /// <summary>
    /// Progress from 0 to 1.
    /// </summary>
    public double Progress
    {
        get => _progress;
        private set => Set(ref _progress, value);
    }

    /// <summary>
    /// Creates a command which shows errors of an asynchronous operation.
    /// </summary>
    protected SimpleCommand CreateCommand(Func<Task> operation) => new(_ => Execute(operation));

    /// <summary>
    /// Starts an operation and shows its errors.
    /// </summary>
    public async void Execute(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    /// <summary>
    /// Executes a long operation which can be cancelled by the user.
    /// </summary>
    /// <returns>Has the operation been finished.</returns>
    protected async Task<bool> RunAsync(string text, Func<CancellationToken, Task> operation)
    {
        if (IsBusy)
        {
            return false;
        }

        var cancellation = _cancellation = new CancellationTokenSource();
        (BusyText, Progress, IsBusy) = (text, 0, true);

        try
        {
            await operation(cancellation.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exc)
        {
            OnError(exc);
            return false;
        }
        finally
        {
            _cancellation = null;
            cancellation.Dispose();
            IsBusy = false;
        }
    }

    #endregion

    /// <param name="context">Services.</param>
    /// <param name="canReplace">Can the result replace all questions of the opened document.</param>
    /// <param name="canMoveFrames">Can files be moved from one question to another.</param>
    protected WizardViewModel(WizardContext context, bool canReplace, bool canMoveFrames)
    {
        _context = context;
        Preview = new PreviewViewModel { CanMoveFrames = canMoveFrames };
        _updateTimer.Tick += (_, _) => Update();

        Create = new AsyncCommand(_ => CreateAsync()) { CanBeExecuted = false };
        Cancel = new SimpleCommand(_ => _cancellation?.Cancel()) { CanBeExecuted = false };

        Attach(_structure);
        Attach(_info);
        Attach(_pictures);

        Target = new TargetViewModel(context.Document, canReplace);

        Target.Changed += () =>
        {
            OnPropertyChanged(nameof(CreateTitle));
            ScheduleUpdate();
        };

        context.Main.DocList.CollectionChanged += DocList_CollectionChanged;
    }

    /// <summary>
    /// Accepts anything from the clipboard: texts, cells of a spreadsheet, files copied in Finder.
    /// </summary>
    public abstract Task PasteAsync();

    /// <summary>
    /// Sets a property which does not affect the result.
    /// </summary>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// Replaces a group of options.
    /// </summary>
    protected void SetGroup<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) where T : WizardOptions
    {
        Detach(field);
        Attach(value);
        field = value;
        OnPropertyChanged(propertyName);
    }

    /// <summary>
    /// Updates the preview after every change of these options.
    /// </summary>
    protected void Attach(WizardOptions options)
    {
        if (_groups.Add(options))
        {
            options.Changed += ScheduleUpdate;
        }
    }

    private void Detach(WizardOptions options)
    {
        if (_groups.Remove(options))
        {
            options.Changed -= ScheduleUpdate;
        }
    }

    private void DocList_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var document in e.OldItems?.OfType<QDocument>() ?? [])
        {
            if (document == Target.Document)
            {
                Target.RemoveDocument();
            }

            OnDocumentClosed(document);
        }

        if (e.NewItems?.OfType<QDocument>().Any() == true)
        {
            OnDocumentOpened();
        }
    }

    /// <summary>
    /// Called when a document has been opened: it can contain necessary files.
    /// </summary>
    protected virtual void OnDocumentOpened() { }

    /// <summary>
    /// Called when a document has been closed: its files are not available any more.
    /// </summary>
    protected virtual void OnDocumentClosed(QDocument document) { }

    private void UpdateCommands()
    {
        Create.CanBeExecuted = !IsBusy && Draft.Rounds.Count > 0;
        Cancel.CanBeExecuted = IsBusy;
    }

    #region Draft

    /// <summary>
    /// Updates the draft after the current event. While the user is typing, waits for a pause.
    /// </summary>
    protected void ScheduleUpdate()
    {
        var time = Environment.TickCount64;

        _updateTimer.Stop();
        _updateTimer.Interval = TimeSpan.FromMilliseconds(time < _changeEnd ? UpdateDelay : 0);
        _updateTimer.Start();
        _changeEnd = time + UpdateDelay;
    }

    /// <summary>
    /// Creates a draft in accordance with current options.
    /// </summary>
    protected abstract PackageDraft CreateDraft();

    /// <summary>
    /// Updates the draft and the preview immediately.
    /// </summary>
    public void UpdateNow()
    {
        _changeEnd = 0;
        Update();
    }

    private void Update()
    {
        _updateTimer.Stop();

        try
        {
            Structure.HasOneRound = Target.Selected.Placement == DraftPlacement.ExistingRound;
            Draft = CreateDraft();
            Structure.Show(Draft);
            Preview.Show(Draft);
            UpdateCommands();
            OnDraftUpdated();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    /// <summary>
    /// Called when the draft has been updated.
    /// </summary>
    protected virtual void OnDraftUpdated() { }

    #endregion

    #region Creation

    /// <summary>
    /// Asks the user when there are serious problems.
    /// </summary>
    private bool Confirm()
    {
        if (!ConfirmFiles())
        {
            return false;
        }

        var errorCount = Draft.Problems.Count(problem => problem.Severity == ProblemSeverity.Error);

        if (errorCount > 0 && !PlatformManager.Instance.ConfirmExclamationWithWindow(Loc.T(
            $"В исходных данных есть ошибки ({errorCount}), вопросы с ними придётся исправить вручную. Продолжить?",
            $"There are errors in the source data ({errorCount}), questions with them have to be fixed manually. Continue?")))
        {
            return false;
        }

        // A part of the table could be copied by mistake
        var newCount = Draft.Questions.Count();
        var oldCount = Target is { Selected.Placement: DraftPlacement.Replace, Document: { } document } ? document.Package.Rounds.Sum(round => round.Themes.Sum(theme => theme.Questions.Count)) : 0;

        return newCount >= oldCount || PlatformManager.Instance.ConfirmExclamationWithWindow(Loc.T(
            $"Сейчас в пакете {CountText.Questions(oldCount)}, а после замены будет {CountText.Questions(newCount)}. Лишние вопросы удалятся, вернуть их можно будет командой «Отменить». Продолжить?",
            $"The package has {CountText.Questions(oldCount)} now and will have {CountText.Questions(newCount)} after the replacement. The rest will be removed, \"Undo\" can return them. Continue?"));
    }

    /// <summary>
    /// Checks that quality control allows all files. Offers to reduce big pictures.
    /// </summary>
    private bool ConfirmFiles()
    {
        var bigPictureCount = Draft.Media.Files.Count(file => file.Source.ContentType == ContentTypes.Image && DraftChecker.IsTooBig(file.Source));

        if (IsQualityRequired && !Pictures.IsEnabled && bigPictureCount > 0)
        {
            if (!PlatformManager.Instance.Confirm(Loc.T(
                $"Контроль качества не пропустит большие картинки: {WizardText.Files(bigPictureCount)}. Уменьшить картинки при добавлении? Исходные файлы не изменятся.",
                $"Quality control does not allow big pictures: {WizardText.Files(bigPictureCount)}. Reduce pictures when they are added? Source files will not be changed.")))
            {
                return false;
            }

            Pictures.IsEnabled = true;
            UpdateNow();
        }

        var problems = Draft.Problems.Where(problem => problem.IsBlocking).Select(problem => $"• {problem.Message}").ToArray();

        if (problems.Length > 0)
        {
            PlatformManager.Instance.Inform(
                $"{Loc.T("Контроль качества не пропустит эти файлы. Замените их или отключите контроль качества", "Quality control does not allow these files. Replace them or turn off quality control")}:\n{string.Join('\n', problems)}",
                true);
        }

        return problems.Length == 0;
    }

    private async Task CreateAsync()
    {
        if (IsBusy)
        {
            return;
        }

        UpdateNow(); // Options could have been changed a moment ago

        if (Draft.Rounds.Count == 0 || !Confirm())
        {
            return;
        }

        var draft = Draft;
        var (document, target) = (Target.Document, Target.Selected);
        var hasQualityControl = IsQualityRequired;
        var info = Info.CreateInfo(draft.Info);
        var progress = new Progress<WizardProgress>(value => Progress = value.Total == 0 ? 0 : (double)value.Done / value.Total);

        var isFinished = await RunAsync(Loc.T("Подготовка файлов…", "Preparing files…"), async cancellationToken =>
        {
            var existingFiles = target.Placement == null || document == null ? null : DraftPreparer.FindExistingFiles(document, draft.Media.Files);
            var files = await DraftPreparer.PrepareAsync(draft.Media.Files, Pictures.CreateReduction(), hasQualityControl, existingFiles, progress, cancellationToken);

            if (target.Placement == null)
            {
                var newDocument = await Task.Run(() => DraftInstaller.CreateDocument(draft, info, files, _context.DocumentFactory), CancellationToken.None);

                if (cancellationToken.IsCancellationRequested)
                {
                    newDocument.Dispose();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                OnNewItem(newDocument);
                return;
            }

            // The document could be closed while files were being prepared
            if (document == null || !_context.Main.DocList.Contains(document))
            {
                throw new InvalidOperationException(Loc.T("Пакет, в который добавляются вопросы, закрыт", "The target package is closed"));
            }

            if (target.Round != null && !document.Package.Rounds.Contains(target.Round))
            {
                throw new InvalidOperationException(Loc.T("Раунд, в который добавляются темы, удалён", "The target round is removed"));
            }

            EditCommands.Flush();
            var description = target.Placement == DraftPlacement.Replace && Info.AreChangesAccepted ? draft.Info : null;
            var item = DraftInstaller.AddToDocument(document, draft, files, target.Placement.Value, target.Round, description);
            App.Current?.MainWindow?.Activate(document);
            document.Navigate.Execute(item);
        });

        if (isFinished)
        {
            OnClosed();
        }
    }

    #endregion

    protected override void Dispose(bool disposing)
    {
        _cancellation?.Cancel();
        _context.Main.DocList.CollectionChanged -= DocList_CollectionChanged;
        Target.RemoveDocument();

        foreach (var options in _groups.ToArray())
        {
            Detach(options); // Options can be used by the next wizard
        }

        _updateTimer.Stop();
        base.Dispose(disposing);
    }
}
