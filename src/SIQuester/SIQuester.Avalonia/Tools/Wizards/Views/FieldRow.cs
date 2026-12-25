using Avalonia;
using Avalonia.Controls;
using System.Collections.Specialized;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Caption and an editor. Captions of all rows have the same width, so editors are aligned.
/// </summary>
internal sealed class FieldRow : Grid
{
    public static readonly StyledProperty<string?> CaptionProperty = AvaloniaProperty.Register<FieldRow, string?>(nameof(Caption));

    /// <summary>
    /// Width of the caption. A proportional width (2*) gives the editor one and a half times more space.
    /// </summary>
    public static readonly StyledProperty<GridLength> CaptionWidthProperty = AvaloniaProperty.Register<FieldRow, GridLength>(nameof(CaptionWidth), new GridLength(148));

    /// <summary>
    /// The editor takes the whole width under the caption. Used for lists with long names.
    /// </summary>
    public static readonly StyledProperty<bool> IsStackedProperty = AvaloniaProperty.Register<FieldRow, bool>(nameof(IsStacked));

    private readonly TextBlock _caption = new() { Classes = { "caption" } };

    public string? Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    /// <inheritdoc cref="CaptionWidthProperty" />
    public GridLength CaptionWidth
    {
        get => GetValue(CaptionWidthProperty);
        set => SetValue(CaptionWidthProperty, value);
    }

    /// <inheritdoc cref="IsStackedProperty" />
    public bool IsStacked
    {
        get => GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    public FieldRow()
    {
        RowDefinitions = new RowDefinitions("Auto,Auto");
        _caption[!TextBlock.TextProperty] = this[!CaptionProperty];
        Children.Add(_caption);
        SetLayout();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsStackedProperty || change.Property == CaptionWidthProperty)
        {
            SetLayout();
        }
    }

    private void SetLayout()
    {
        ColumnDefinitions = IsStacked
            ? new ColumnDefinitions("*")
            : [new ColumnDefinition(CaptionWidth), new ColumnDefinition(CaptionWidth.IsStar ? CaptionWidth.Value * 1.5 : 1, GridUnitType.Star)];

        RowSpacing = IsStacked ? 4 : 0;

        foreach (var child in Children)
        {
            Place(child);
        }
    }

    protected override void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var child in e.NewItems?.OfType<Control>() ?? [])
        {
            Place(child);
        }

        base.ChildrenChanged(sender, e);
    }

    private void Place(Control child)
    {
        var isEditor = child != _caption;
        SetColumn(child, isEditor && !IsStacked ? 1 : 0);
        SetRow(child, isEditor && IsStacked ? 1 : 0);
    }
}
