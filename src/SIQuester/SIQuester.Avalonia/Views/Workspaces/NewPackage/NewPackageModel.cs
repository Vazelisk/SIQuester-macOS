using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.PlatformSpecific;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.NewPackage;

/// <summary>
/// Extends the wizard of the original editor with ready sets of parameters, different numbers of themes in rounds
/// and a preview of the structure to be created.
/// </summary>
/// <remarks>
/// Packages made of parameters are built here. Everything else (demo package, user templates etc.) is created by <see cref="NewViewModel" />.
/// </remarks>
public sealed class NewPackageModel : ModelViewBase
{
    public const int MaximumRoundCount = 50;
    public const int MaximumThemeCount = 50;
    public const int MaximumQuestionCount = 50;
    public const int MaximumBasePrice = 100_000;

    /// <summary>
    /// A larger package takes too much time to be opened. Most likely it is a typing mistake.
    /// </summary>
    internal const int MaximumTotalQuestions = 5000;

    private const string PackageDateFormat = "dd.MM.yyyy";

    private readonly MainViewModel _main;
    private readonly IDocumentViewModelFactory _documentFactory;
    private readonly Dictionary<PackageStart, IReadOnlyList<RoundOutline>> _outlines = [];

    private PackageStart _selected;
    private PackageLayout _layout;
    private int _themeCount;
    private bool _isShowing;
    private string? _outlineError;

    internal NewPackageModel(NewViewModel source, MainViewModel main, IDocumentViewModelFactory documentFactory)
    {
        Source = source;
        _main = main;
        _documentFactory = documentFactory;

        foreach (var start in PackageStarts.Create(source.Templates))
        {
            Starts.Add(start);
        }

        _selected = Starts[0];
        _layout = _selected.Layout ?? PackageLayout.Classic;
        _themeCount = _layout.RoundThemes[0];
        source.Templates.CollectionChanged += Templates_CollectionChanged;

        ShowLayout();
    }

    /// <summary>
    /// View model of the original wizard.
    /// </summary>
    public NewViewModel Source { get; }

    /// <summary>
    /// Available ways to start a package.
    /// </summary>
    public ObservableCollection<PackageStart> Starts { get; } = [];

    /// <summary>
    /// Name used when the user leaves the field empty.
    /// </summary>
    public string DefaultName => Resources.SIGameQuestions;

    public PackageStart Selected
    {
        get => _selected;
        set
        {
            if (value == null || _selected == value) // The list clears its selection while items are being removed
            {
                return;
            }

            Select(value);

            if (value.Layout == null)
            {
                ShowTemplate();
                return;
            }

            // A custom package keeps the numbers of the previous choice: they are a starting point for changes
            if (!value.IsCustom)
            {
                _layout = value.Layout;
                _themeCount = _layout.RoundThemes[0];
                OnParametersChanged();
            }

            ShowLayout();
        }
    }

    private void Select(PackageStart start)
    {
        _selected = start;
        Source.CurrentTemplate = start.Template;
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasQualityControl));
    }

    /// <summary>
    /// Is the quality control flag set by the wizard. Packages made of template files keep the flag of the template.
    /// </summary>
    public bool HasQualityControl => !_selected.IsOwn && _selected.Template.Type != PackageType.Demo;

    #region Parameters

    public int RoundCount
    {
        get => _layout.RoundThemes.Count;
        set => Change(_layout with { RoundThemes = [.. _layout.RoundThemes.Concat(Enumerable.Repeat(_themeCount, value)).Take(value)] });
    }

    /// <summary>
    /// Number of themes in every round. The number of a particular round can be changed in <see cref="Rounds" />.
    /// </summary>
    public int ThemeCount
    {
        get => _themeCount;
        set
        {
            _themeCount = value;
            Change(_layout with { RoundThemes = [.. Enumerable.Repeat(value, RoundCount)] });
        }
    }

    public int QuestionCount
    {
        get => _layout.QuestionCount;
        set => Change(_layout with { QuestionCount = value });
    }

    public int BasePrice
    {
        get => _layout.BasePrice;
        set => Change(_layout with { BasePrice = value });
    }

    public bool HasFinal
    {
        get => _layout.HasFinal;
        set => Change(_layout with { HasFinal = value });
    }

    public int FinalThemeCount
    {
        get => _layout.FinalThemeCount;
        set => Change(_layout with { FinalThemeCount = value });
    }

    /// <summary>
    /// Applies parameters changed by the user.
    /// </summary>
    private void Change(PackageLayout layout)
    {
        _layout = layout;

        // Changed parameters are not a ready set any more
        if (!_selected.IsCustom)
        {
            Select(Starts.First(start => start.IsCustom));
        }

        OnParametersChanged();
        ShowLayout();
    }

    private void OnParametersChanged()
    {
        OnPropertyChanged(nameof(RoundCount));
        OnPropertyChanged(nameof(ThemeCount));
        OnPropertyChanged(nameof(QuestionCount));
        OnPropertyChanged(nameof(BasePrice));
        OnPropertyChanged(nameof(HasFinal));
        OnPropertyChanged(nameof(FinalThemeCount));
    }

    #endregion

    #region Structure

    /// <summary>
    /// Rounds to be created.
    /// </summary>
    public ObservableCollection<RoundRow> Rounds { get; } = [];

    /// <summary>
    /// Are there any rounds to show.
    /// </summary>
    public bool HasRounds => Rounds.Count > 0;

    /// <summary>
    /// Error of reading a template file.
    /// </summary>
    public string? OutlineError
    {
        get => _outlineError;
        private set
        {
            if (_outlineError != value)
            {
                _outlineError = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Number of rounds, themes and questions.
    /// </summary>
    public string Summary { get; private set; } = "";

    /// <summary>
    /// Is the package too large to be created.
    /// </summary>
    public bool IsTooLarge => _selected.HasLayout && _layout.TotalQuestions > MaximumTotalQuestions;

    public string TooLargeMessage { get; } = Loc.T(
        $"Слишком много вопросов. За один раз можно создать не больше {MaximumTotalQuestions}",
        $"Too many questions. Up to {MaximumTotalQuestions} questions can be created at once");

    /// <summary>
    /// Can the package be created with the current parameters.
    /// </summary>
    public bool CanCreate => !IsTooLarge && OutlineError == null;

    /// <summary>
    /// Shows rounds described by the parameters.
    /// </summary>
    private void ShowLayout()
    {
        // Rows are reused: the user can be typing in one of them
        var rows = Rounds.Where((row, index) => row.IsEditable && row.Name == _layout.GetRoundName(index)).Take(RoundCount).ToList();
        _isShowing = true;

        for (var i = 0; i < RoundCount; i++)
        {
            var themeCount = _layout.RoundThemes[i];
            var prices = PackageOutline.FormatPrices([.. _layout.GetPrices(i)]);

            if (i < rows.Count)
            {
                rows[i].ThemeCount = themeCount;
                rows[i].Prices = prices;
            }
            else
            {
                rows.Add(new RoundRow(_layout.GetRoundName(i), themeCount, prices, false, OnRowChanged));
            }
        }

        _isShowing = false;

        if (_layout.HasFinal)
        {
            rows.Add(CreateFinalRow(Resources.FinalName, _layout.FinalThemeCount));
        }

        ShowRows(rows, FormatSummary(_layout.TotalRounds, _layout.TotalThemes, _layout.TotalQuestions));
    }

    private void OnRowChanged()
    {
        if (!_isShowing)
        {
            Change(_layout with { RoundThemes = [.. Rounds.Where(row => row.IsEditable).Select(row => row.ThemeCount)] });
        }
    }

    /// <summary>
    /// Shows the structure of the selected template.
    /// </summary>
    private async void ShowTemplate()
    {
        var start = _selected;

        if (!start.IsOwn && start.Template.Type is PackageType.ThemesCollection or PackageType.Empty)
        {
            ShowOutline(start.Template.Type == PackageType.Empty ? [] : [new RoundOutline(Resources.ThemesCollection, false, 0, 0, "")]);
            return;
        }

        if (!_outlines.TryGetValue(start, out var outline))
        {
            ShowRows([], "");

            try
            {
                var path = GetTemplatePath(start.Template);
                outline = _outlines[start] = await Task.Run(() => PackageOutline.Load(path));
            }
            catch (Exception exc)
            {
                if (_selected == start)
                {
                    ShowRows([], "", $"{Loc.T("Не удалось прочитать шаблон", "The template cannot be read")}: {exc.GetDescription()}");
                }

                return;
            }
        }

        if (_selected == start)
        {
            ShowOutline(outline);
        }
    }

    private static string GetTemplatePath(PackageTemplate template) => template.FileName != null
        ? Path.Combine(IPackageTemplatesRepository.TemplateFolder, template.FileName)
        : Path.Combine(
            AppFolders.ContentFolder,
            AppSettings.TemplatesFolderName,
            AppSettings.Default.Language == "ru-RU" ? "SIGameTestNew.siq" : "SIGameTestEn.siq");

    private void ShowOutline(IReadOnlyList<RoundOutline> rounds) => ShowRows(
        [.. rounds.Select(round => round.IsFinal ? CreateFinalRow(round.Name, round.ThemeCount) : new RoundRow(round.Name, round.ThemeCount, round.Prices))],
        FormatSummary(rounds.Count, rounds.Sum(round => round.ThemeCount), rounds.Sum(round => round.QuestionCount)));

    private static RoundRow CreateFinalRow(string name, int themeCount) =>
        new(name, themeCount, Loc.T("по одному вопросу в теме", "one question in a theme"), true);

    private static string FormatSummary(int rounds, int themes, int questions) => rounds == 0
        ? Loc.T("Пакет без раундов", "Package without rounds")
        : $"{CountText.Rounds(rounds)}, {CountText.Themes(themes)}, {CountText.Questions(questions)}";

    private void ShowRows(IReadOnlyList<RoundRow> rows, string summary, string? error = null)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (i >= Rounds.Count)
            {
                Rounds.Add(rows[i]);
            }
            else if (Rounds[i] != rows[i])
            {
                Rounds[i] = rows[i];
            }
        }

        while (Rounds.Count > rows.Count)
        {
            Rounds.RemoveAt(Rounds.Count - 1);
        }

        Summary = summary;
        OutlineError = error;
        OnPropertyChanged(nameof(HasRounds));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(IsTooLarge));
        OnPropertyChanged(nameof(CanCreate));
    }

    #endregion

    #region Commands

    private void Templates_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var template in e.OldItems?.OfType<PackageTemplate>() ?? [])
        {
            if (Starts.FirstOrDefault(start => start.Template == template) is not { } removed)
            {
                continue;
            }

            var index = Starts.IndexOf(removed);
            Starts.RemoveAt(index);

            if (removed.Group != null && index < Starts.Count)
            {
                Starts[index] = Starts[index] with { Group = removed.Group };
            }

            Selected = Starts[Math.Min(index, Starts.Count - 1)];
        }
    }

    /// <summary>
    /// Removes the selected template saved by the user. The user is asked for a confirmation.
    /// </summary>
    public void RemoveTemplate()
    {
        if (_selected.IsOwn)
        {
            Source.RemoveTemplate.Execute(null);
            Source.CurrentTemplate = _selected.Template; // The wizard has selected its first template
        }
    }

    /// <summary>
    /// Creates the package and replaces the wizard tab with it.
    /// </summary>
    public void Create()
    {
        if (!CanCreate)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Source.PackageName))
        {
            Source.PackageName = DefaultName;
        }

        var settings = AppSettings.Default;
        settings.HasChanges |= settings.UseQualityControl != Source.QualityControl; // The setting does not report about its changes

        if (!_selected.HasLayout)
        {
            Source.Create.Execute(null);
            return;
        }

        var document = SIDocument.Create(Source.PackageName.Trim(), (Source.PackageAuthor ?? "").Trim());
        _layout.Fill(document.Package);

        document.Package.HasQualityControl = settings.UseQualityControl = Source.QualityControl;
        document.Package.Language = settings.Language ?? "";
        document.Package.Date = DateTime.Now.ToString(PackageDateFormat, CultureInfo.InvariantCulture);

        _main.DocList.Add(_documentFactory.CreateViewModelFor(document));
        Source.Close.Execute(null);
    }

    #endregion

    protected override void Dispose(bool disposing)
    {
        Source.Templates.CollectionChanged -= Templates_CollectionChanged;
        base.Dispose(disposing);
    }
}
