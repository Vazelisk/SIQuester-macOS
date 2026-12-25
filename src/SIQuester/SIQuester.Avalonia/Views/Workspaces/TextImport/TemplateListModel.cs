using SIQuester.ViewModel;
using System.Collections.ObjectModel;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Templates which describe the text, and the order of answers in it.
/// </summary>
public sealed class TemplateListModel : ModelViewBase
{
    private readonly TemplateItem[] _templates = [.. Enum.GetValues<TemplateKind>().Select(kind => new TemplateItem(kind))];
    private FragmentItem? _fragment;
    private bool _isStandardLogic = true;
    private bool _isUpdating;

    internal TemplateListModel()
    {
        foreach (var template in _templates)
        {
            template.Changed += OnChanged;
        }

        UpdateItems();
    }

    /// <summary>
    /// Raised when the user changes a template.
    /// </summary>
    internal event Action? Changed;

    /// <summary>
    /// Raised when the order of answers is changed.
    /// </summary>
    internal event Action? LogicChanged;

    /// <summary>
    /// Templates which can be edited now.
    /// </summary>
    public ObservableCollection<TemplateItem> Items { get; } = [];

    /// <summary>
    /// Does an answer follow its question. Otherwise a group of questions is followed by a group of answers.
    /// </summary>
    public bool IsStandardLogic
    {
        get => _isStandardLogic;
        set
        {
            if (_isStandardLogic != value)
            {
                _isStandardLogic = value;
                OnPropertyChanged();
                UpdateItems();
                LogicChanged?.Invoke();
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Is there a template of questions.
    /// </summary>
    public bool HasQuestion => !IsEmpty(TemplateKind.Question);

    /// <summary>
    /// The first template with an error.
    /// </summary>
    internal TemplateItem? Wrong => _templates.FirstOrDefault(template => template.Error != null && IsNeeded(template.Kind));

    /// <summary>
    /// Is there everything required to read questions.
    /// </summary>
    internal bool IsReady => HasQuestion && Wrong == null && (_isStandardLogic || !IsEmpty(TemplateKind.Answer));

    /// <summary>
    /// Replaces all templates.
    /// </summary>
    internal void Load(TemplateSet templates) => Update(() =>
    {
        IsStandardLogic = templates.IsStandardLogic;

        foreach (var template in _templates)
        {
            template.Load(templates.Get(template.Kind));
        }
    });

    /// <summary>
    /// Gets current templates.
    /// </summary>
    internal TemplateSet GetTemplates() => new()
    {
        IsStandardLogic = _isStandardLogic,
        Variants = _templates.ToDictionary(template => template.Kind, template => (IReadOnlyList<string>)[.. template.Variants])
    };

    /// <summary>
    /// Keeps current variants of all templates: a changed template becomes a new variant.
    /// </summary>
    internal void KeepVariants() => Update(() =>
    {
        foreach (var template in _templates)
        {
            template.KeepVariants();
        }
    });

    /// <summary>
    /// Shows only templates which can affect the fragment.
    /// </summary>
    /// <param name="fragment">Fragment being repaired. Null when all templates are required.</param>
    internal void ShowFor(FragmentItem? fragment)
    {
        _fragment = fragment;
        UpdateItems();
    }

    private void UpdateItems()
    {
        TemplateItem[] items = [.. _templates.Where(template => IsNeeded(template.Kind))];

        if (_fragment is { } fragment)
        {
            // The order is the same as in the fragment: names of the next round and theme follow the last question
            items = [.. items.Where(template => IsUsed(template.Kind, fragment)).OrderBy(template => template.Kind is TemplateKind.Round or TemplateKind.Theme)];
        }

        if (Items.SequenceEqual(items))
        {
            return;
        }

        Items.Clear();

        foreach (var item in items)
        {
            Items.Add(item);
        }
    }

    private bool IsEmpty(TemplateKind kind) => _templates[(int)kind].IsEmpty;

    /// <summary>
    /// Is the template required by the current order of answers.
    /// </summary>
    private bool IsNeeded(TemplateKind kind) => !_isStandardLogic || kind is not (TemplateKind.Separator or TemplateKind.Answer);

    /// <summary>
    /// Can the template affect the fragment.
    /// </summary>
    private bool IsUsed(TemplateKind kind, FragmentItem fragment) => kind switch
    {
        TemplateKind.Package => fragment.IsHeader,
        TemplateKind.Round or TemplateKind.Theme => fragment.IsHeader || fragment.IsLast && (_isStandardLogic || fragment.IsAnswer),
        TemplateKind.Question => fragment is { IsHeader: false, IsAnswer: false },
        TemplateKind.Separator => fragment is { IsLast: true, IsHeader: false, IsAnswer: false },
        _ => fragment.IsAnswer
    };

    /// <summary>
    /// Changes templates without notifications about every change.
    /// </summary>
    private void Update(Action action)
    {
        _isUpdating = true;
        action();
        _isUpdating = false;
        OnPropertyChanged(nameof(HasQuestion));
    }

    private void OnChanged()
    {
        if (!_isUpdating)
        {
            OnPropertyChanged(nameof(HasQuestion));
            Changed?.Invoke();
        }
    }
}
