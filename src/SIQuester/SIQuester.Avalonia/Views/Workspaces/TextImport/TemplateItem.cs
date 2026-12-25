using SIQuester.ViewModel;
using System.Collections.ObjectModel;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Template with its variants in the editor.
/// </summary>
/// <remarks>
/// A text can contain several formats. When the reading stops at a fragment, a changed template becomes a new variant,
/// so fragments which have already been read stay correct.
/// </remarks>
public sealed class TemplateItem : ModelViewBase
{
    private int _index;
    private bool _areVariantsKept;

    internal TemplateItem(TemplateKind kind)
    {
        Kind = kind;
        Objects = TextObjects.Get(kind);
        Analyze();
    }

    /// <summary>
    /// Raised when the template is changed.
    /// </summary>
    internal event Action? Changed;

    public TemplateKind Kind { get; }

    public string Name => Kind switch
    {
        TemplateKind.Package => Resources.Package,
        TemplateKind.Round => Resources.Round,
        TemplateKind.Theme => Resources.Theme,
        TemplateKind.Question => Resources.Question,
        TemplateKind.Separator => Resources.Separator,
        _ => Resources.Answer
    };

    /// <summary>
    /// Objects which can be inserted.
    /// </summary>
    public IReadOnlyList<TextObject> Objects { get; }

    public ObservableCollection<string> Variants { get; } = [""];

    public bool HasVariants => Variants.Count > 1;

    /// <summary>
    /// Template text in the editor.
    /// </summary>
    public string Text
    {
        get => Variants[_index];
        set
        {
            value ??= "";

            if (Variants[_index] == value)
            {
                return;
            }

            if (_areVariantsKept)
            {
                Add(value);
            }
            else
            {
                Variants[_index] = value;
                OnTextChanged();
            }
        }
    }

    /// <summary>
    /// Description of an error in the template.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Colours of objects in the template.
    /// </summary>
    public IReadOnlyList<TextHighlight> Highlights { get; private set; } = [];

    internal bool IsEmpty => Variants.All(string.IsNullOrWhiteSpace);

    /// <summary>
    /// Replaces all variants.
    /// </summary>
    internal void Load(IReadOnlyList<string> variants)
    {
        _areVariantsKept = false;
        _index = 0;
        Variants.Clear();

        foreach (var variant in variants.DefaultIfEmpty(""))
        {
            Variants.Add(variant);
        }

        OnTextChanged();
    }

    /// <summary>
    /// Keeps current variants: the next change will create a new one.
    /// </summary>
    internal void KeepVariants()
    {
        var text = Text;
        _areVariantsKept = true;

        // Only different and not empty variants are useful
        for (var i = Variants.Count - 1; i >= 0 && Variants.Count > 1; i--)
        {
            if (string.IsNullOrWhiteSpace(Variants[i]) || Variants.IndexOf(Variants[i]) < i)
            {
                Variants.RemoveAt(i);
            }
        }

        _index = Math.Max(0, Variants.IndexOf(text));
        OnTextChanged();
    }

    /// <summary>
    /// Shows a variant in the editor.
    /// </summary>
    public void Select(string variant)
    {
        var index = Variants.IndexOf(variant);

        if (index > -1)
        {
            _index = index;
            OnTextChanged();
        }
    }

    /// <summary>
    /// Adds a copy of the current variant.
    /// </summary>
    public void AddVariant() => Add(Text);

    /// <summary>
    /// Removes the current variant.
    /// </summary>
    public void RemoveVariant()
    {
        if (HasVariants)
        {
            Variants.RemoveAt(_index);
            _index = Math.Max(0, _index - 1);
            OnTextChanged();
        }
    }

    private void Add(string variant)
    {
        _areVariantsKept = false;
        Variants.Add(variant);
        _index = Variants.Count - 1;
        OnTextChanged();
    }

    private void OnTextChanged()
    {
        Analyze();
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(HasVariants));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(Highlights));
        Changed?.Invoke();
    }

    private void Analyze()
    {
        Highlights = TemplateNotation.GetHighlights(Text, Objects);
        Error = null;

        foreach (var variant in Variants)
        {
            try
            {
                TemplateNotation.Parse(variant, Objects);
            }
            catch (TemplateFormatException exc)
            {
                Error = exc.Message;
                break;
            }
        }
    }
}
