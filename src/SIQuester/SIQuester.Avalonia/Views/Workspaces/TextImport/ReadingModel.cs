using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Collections.ObjectModel;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// The second step of the import: fragments of the text are read by templates.
/// Fragments which cannot be read are repaired one by one.
/// </summary>
public sealed class ReadingModel : ModelViewBase
{
    /// <summary>
    /// Delay between typing and the check of fragments.
    /// </summary>
    private static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(250);

    private readonly TemplateSet? _lastTemplates = TemplateStorage.Load();

    private SplitResult _split = new();
    private CancellationTokenSource? _checking;
    private FragmentItem? _current;
    private bool _isRepairing;

    internal ReadingModel()
    {
        Templates.Changed += () => StartCheck(TypingDelay);
        Templates.LogicChanged += OnLogicChanged;
    }

    /// <summary>
    /// Raised when the user wants to return to the text.
    /// </summary>
    internal event Action? Returned;

    /// <summary>
    /// Raised when everything has been read and the package can be created.
    /// </summary>
    internal event Action? Finished;

    #region Fragments

    /// <summary>
    /// Fragments of the text: its header and questions.
    /// </summary>
    public ObservableCollection<FragmentItem> Fragments { get; } = [];

    /// <summary>
    /// Fragment shown in the editor.
    /// </summary>
    public FragmentItem? Current
    {
        get => _current;
        set
        {
            // The list has no selected item while it is being filled
            if (value != null && _current != value)
            {
                _current = value;
                OnPropertyChanged();
                UpdateTemplates();
                OnStateChanged();
            }
        }
    }

    /// <summary>
    /// Number of fragments which cannot be read.
    /// </summary>
    public int ProblemCount => Fragments.Count(item => item.IsProblem);

    /// <summary>
    /// Number of fragments which will be moved to comments as they are.
    /// </summary>
    public int SkippedCount => Fragments.Count(item => item.IsSkipped);

    /// <summary>
    /// Shows a divided text.
    /// </summary>
    internal void Open(SplitResult split)
    {
        _split = split;
        IsRepairing = false;
        FillFragments();

        if (!Templates.HasQuestion && AppSettings.Default.AutomaticTextImport)
        {
            DetectTemplates();
        }
        else
        {
            StartCheck(TimeSpan.Zero);
        }
    }

    /// <summary>
    /// Gets the text with all corrections.
    /// </summary>
    internal string GetText() => string.Concat(Fragments.Select(item => item.Text));

    private void FillFragments()
    {
        Fragments.Clear();

        foreach (var group in _split.Groups)
        {
            foreach (var fragment in group)
            {
                var item = new FragmentItem(fragment, fragment == group[^1], Templates.IsStandardLogic);
                item.Changed += () => StartCheck(TypingDelay);
                Fragments.Add(item);
            }
        }

        Current = Fragments[0];
    }

    private void OnLogicChanged()
    {
        if (Fragments.Count > 0)
        {
            _split = _split with { Groups = GetGroups((_, fragment) => fragment) }; // Corrections are kept
            FillFragments();
        }
    }

    private IReadOnlyList<IReadOnlyList<T>> GetGroups<T>(Func<FragmentItem, TextFragment, T> select) =>
    [
        .. Fragments
            .GroupBy(item => item.Fragment.Group)
            .Select(group => (IReadOnlyList<T>)[.. group.Select(item => select(item, item.Fragment with { Text = item.Text }))])
    ];

    #endregion

    #region Templates

    /// <summary>
    /// Templates which describe the text.
    /// </summary>
    public TemplateListModel Templates { get; } = new();

    /// <summary>
    /// Are there templates of the previous import.
    /// </summary>
    public bool HasLastTemplates => _lastTemplates != null;

    /// <summary>
    /// Finds templates automatically.
    /// </summary>
    public void DetectTemplates()
    {
        var groups = GetGroups((_, fragment) => fragment);
        LoadTemplates(TemplateDetector.Detect(groups, !TemplateDetector.HasSeparateAnswers(groups)));
    }

    /// <summary>
    /// Loads templates of the "СНС" project.
    /// </summary>
    public void LoadSnsTemplates() => LoadTemplates(TemplateSet.Sns);

    /// <summary>
    /// Loads templates of the previous import.
    /// </summary>
    public void LoadLastTemplates()
    {
        if (_lastTemplates != null)
        {
            LoadTemplates(_lastTemplates);
        }
    }

    private void LoadTemplates(TemplateSet templates)
    {
        Templates.Load(templates);
        StartCheck(TimeSpan.Zero);
    }

    /// <summary>
    /// During the repair only templates which can affect the current fragment are shown.
    /// </summary>
    private void UpdateTemplates() => Templates.ShowFor(_isRepairing ? _current : null);

    #endregion

    #region State

    /// <summary>
    /// Are fragments with problems being repaired. Since that moment templates are not replaced, they get new variants.
    /// </summary>
    public bool IsRepairing
    {
        get => _isRepairing;
        private set
        {
            _isRepairing = value;
            OnPropertyChanged();
            UpdateTemplates();
            OnStateChanged();
        }
    }

    /// <summary>
    /// Is there everything required to read questions.
    /// </summary>
    public bool IsReady => Templates.IsReady;

    private bool HasProblems => IsReady && ProblemCount > 0;

    private int DoubtfulCount => Fragments.Count(item => item.IsDoubtful);

    /// <summary>
    /// General explanation of the current state.
    /// </summary>
    public string Info
    {
        get
        {
            if (_isRepairing)
            {
                return Loc.T(
                    "Исправьте текст фрагмента или шаблон. Изменённый шаблон станет ещё одним вариантом, уже распознанные вопросы не пострадают",
                    "Correct the text of the fragment or the template. A changed template becomes one more variant, questions which have already been recognized will not suffer");
            }

            if (HasProblems)
            {
                return Loc.T(
                    "Часть текста не подходит под шаблоны, эти фрагменты отмечены знаком «!». Измените шаблоны или исправьте фрагменты по одному",
                    "Some fragments do not match the templates, they are marked with \"!\". Change the templates or correct the fragments one by one");
            }

            if (DoubtfulCount > 0)
            {
                return Loc.T(
                    "Проверьте фрагменты со знаком «!»: похоже, в них по два вопроса, и у второго не указана стоимость. Нажмите «Назад к тексту» и впишите её",
                    "Check the fragments marked with \"!\": it looks like there are two questions in them, and the second one has no price. Press \"Back to the text\" and write it");
            }

            return Templates.HasQuestion
                ? Loc.T(
                    "Проверьте список: цвет показывает, какая часть текста куда попадёт. Если распознано неверно, измените шаблоны",
                    "Check the list: colours show the place of every part of the text in the package. If something is wrong, change the templates")
                : Loc.T(
                    "Опишите формат текста шаблонами. Обычно достаточно нажать «Автоопределение»",
                    "Describe the format of the text with templates. Usually it is enough to press \"Auto-detect\"");
        }
    }

    /// <summary>
    /// Structure of the package and the number of fragments with problems.
    /// </summary>
    public string Summary
    {
        get
        {
            var questions = Fragments.Where(item => item is { IsHeader: false, IsAnswer: false }).ToArray();
            var rounds = Fragments.Count(item => (item.IsSkipped ? item.Match?.Names : item.Match)?.Get(TextObjects.Round) != null);

            string[] parts =
            [
                .. rounds > 0 ? [CountText.Rounds(rounds)] : (string[])[],
                CountText.Themes(questions.DistinctBy(item => item.Fragment.Group).Count()),
                CountText.Questions(questions.Count(item => !item.IsSkipped))
            ];

            return string.Concat(
                string.Join(", ", parts),
                HasProblems ? $". {Loc.T("Не распознано", "Not recognized")}: {CountText.Fragments(ProblemCount)}" : "",
                DoubtfulCount > 0 ? $". {Loc.T("Проверьте", "To check")}: {CountText.Fragments(DoubtfulCount)}" : "",
                SkippedCount > 0 ? $". {Loc.T("Пропущено", "Skipped")}: {CountText.Fragments(SkippedCount)}" : "");
        }
    }

    /// <summary>
    /// Caption of the main button.
    /// </summary>
    public string GoText => !HasProblems
        ? Loc.T("Создать пакет", "Create package")
        : _isRepairing ? Resources.Futher : Loc.T("Исправить ошибки", "Correct errors");

    /// <summary>
    /// What has happened to the current fragment.
    /// </summary>
    public string? Status => Templates.Wrong is { } template
        ? $"{Loc.T("Ошибка в шаблоне", "Error in the template")} «{template.Name}». {template.Error}"
        : _current switch
        {
            { IsProblem: true, Match: { } match } => ReadingProblem.Describe(match),
            { IsSkipped: true } => SkipHint,
            { IsDoubtful: true } => Loc.T("В одном вопросе два ответа", "There are two answers in one question"),
            { IsRead: true } => Loc.T("Фрагмент распознан", "The fragment is recognized"),
            _ => null
        };

    public bool IsCurrentProblem => Templates.Wrong != null || _current?.IsProblem == true;

    public bool IsCurrentRead => !IsCurrentProblem && _current is { IsRead: true, IsDoubtful: false };

    public bool CanSkip => IsReady && _current?.IsProblem == true;

    /// <summary>
    /// Can all remaining problems be skipped at once.
    /// </summary>
    public bool CanSkipAll => CanSkip && ProblemCount > 1;

    public string SkipHint => _current?.IsHeader == true ? Resources.SkipTitle : Resources.SkipPart;

    public bool CanReturnFragment => _current?.IsSkipped == true;

    private void OnStateChanged()
    {
        foreach (var property in (string[])
            [nameof(IsReady), nameof(ProblemCount), nameof(SkippedCount), nameof(Info), nameof(Summary), nameof(GoText), nameof(Status),
                nameof(IsCurrentProblem), nameof(IsCurrentRead), nameof(CanSkip), nameof(CanSkipAll), nameof(SkipHint), nameof(CanReturnFragment)])
        {
            OnPropertyChanged(property);
        }
    }

    #endregion

    #region Reading

    /// <summary>
    /// Current check of fragments.
    /// </summary>
    internal Task Checking { get; private set; } = Task.CompletedTask;

    private void StartCheck(TimeSpan delay)
    {
        OnStateChanged();
        Checking = CheckAsync(delay);
    }

    /// <summary>
    /// Reads all fragments by current templates.
    /// </summary>
    private async Task CheckAsync(TimeSpan delay)
    {
        _checking?.Cancel();
        var cancellation = _checking = new CancellationTokenSource();

        try
        {
            if (!Templates.HasQuestion)
            {
                foreach (var item in Fragments)
                {
                    item.Match = null;
                }
            }

            await Task.Delay(delay, cancellation.Token);

            if (!IsReady)
            {
                return;
            }

            var templates = Templates.GetTemplates();
            var groupCount = _split.Groups.Count;
            var items = Fragments.Select(item => (Item: item, item.Fragment.Group, item.IsLast, item.Text)).ToArray();

            var matches = await Task.Run(() =>
            {
                var reader = new FragmentReader(templates, groupCount);

                return items.Select(item =>
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    return reader.Read(item.Group, item.IsLast, item.Text);
                }).ToArray();
            }, cancellation.Token);

            cancellation.Token.ThrowIfCancellationRequested();

            for (var i = 0; i < items.Length; i++)
            {
                items[i].Item.Match = matches[i];
            }
        }
        catch (OperationCanceledException)
        {
            // Something has been changed again: the next check is already planned
        }
        finally
        {
            if (_checking == cancellation)
            {
                _checking = null;
                OnStateChanged();
            }

            cancellation.Dispose();
        }
    }

    /// <summary>
    /// Goes to the next fragment with a problem. When everything has been read, finishes the step.
    /// </summary>
    public async Task GoAsync()
    {
        StartCheck(TimeSpan.Zero);
        await Checking;

        if (HasProblems)
        {
            GoToNextProblem();
        }
        else if (IsReady)
        {
            Finished?.Invoke();
        }
    }

    private void GoToNextProblem()
    {
        Templates.KeepVariants();

        var start = _isRepairing && _current != null ? Fragments.IndexOf(_current) + 1 : 0;
        IsRepairing = true;
        Current = Fragments.Skip(start).Concat(Fragments).First(item => item.IsProblem);
    }

    /// <summary>
    /// Moves the current fragment to comments as it is and shows the next problem.
    /// </summary>
    public void Skip()
    {
        if (!CanSkip)
        {
            return;
        }

        _current!.IsSkipped = true;

        if (HasProblems)
        {
            GoToNextProblem();
        }

        OnStateChanged();
    }

    /// <summary>
    /// Moves all fragments which cannot be read to comments.
    /// </summary>
    public void SkipAll()
    {
        foreach (var item in Fragments.Where(item => item.IsProblem))
        {
            item.IsSkipped = true;
        }

        OnStateChanged();
    }

    /// <summary>
    /// Cancels skipping of the current fragment.
    /// </summary>
    public void ReturnFragment()
    {
        if (CanReturnFragment)
        {
            _current!.IsSkipped = false;
            OnStateChanged();
        }
    }

    /// <summary>
    /// Returns to the text. Corrections of fragments are kept.
    /// </summary>
    public void Return()
    {
        _checking?.Cancel();
        Returned?.Invoke();
    }

    /// <summary>
    /// Fills the package with everything that has been read. Other fragments are moved to comments.
    /// </summary>
    internal void Fill(Package package) => TextPackageBuilder.Fill(
        package,
        GetGroups((item, fragment) => item.IsRead ? new ReadFragment(fragment, item.Match) : new ReadFragment(fragment, null, item.Match?.Names)),
        Templates.IsStandardLogic,
        _split.IsOrdinal ? AppSettings.Default.QuestionBase : 1);

    #endregion

    protected override void Dispose(bool disposing)
    {
        _checking?.Cancel();
        base.Dispose(disposing);
    }
}
