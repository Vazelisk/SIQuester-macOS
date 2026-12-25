using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows the total time of a question and allows to set the same duration for all its pictures.
/// </summary>
internal sealed class TimelineSummary : WrapPanel
{
    private readonly TextBlock _text = EditorUi.CreateHint("");
    private readonly StackPanel _imageDuration;

    private ContentItemsViewModel? _items;

    /// <summary>
    /// Shown text.
    /// </summary>
    public string? Text => _text.Text;

    /// <summary>
    /// Duration of all pictures. Hidden when there is only one picture.
    /// </summary>
    public DurationBadge Duration { get; } = new(Loc.T("Длительность всех изображений", "Duration of all images"));

    /// <summary>
    /// Raised when editing of the duration is finished from the keyboard: the focus must be returned to the list.
    /// </summary>
    public event Action? Completed;

    public TimelineSummary()
    {
        ItemSpacing = 18;
        Margin = new Thickness(2, 0);

        Duration.ValueChanged += value =>
        {
            if (_items != null)
            {
                ContentOperations.SetDuration(GetImages(_items), value);
            }
        };

        Duration.Completed += () => Completed?.Invoke();

        _imageDuration = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { EditorUi.CreateHint(Loc.T("На каждое изображение", "For every image")), Duration }
        };

        Children.Add(_text);
        Children.Add(_imageDuration);
    }

    private static ContentItemViewModel[] GetImages(IEnumerable<ContentItemViewModel> items) => [.. items.Where(item => item.Model.Type == ContentTypes.Image)];

    public void Update(ContentItemsViewModel items)
    {
        _items = items;

        var images = GetImages(items);
        var time = ContentTime.Calculate(items);

        var count = images.Length == items.Count
            ? Loc.T($"{images.Length} {Loc.Plural(images.Length, "изображение", "изображения", "изображений")}", $"{images.Length} images")
            : Loc.T($"{items.Count} {Loc.Plural(items.Count, "элемент", "элемента", "элементов")}", $"{items.Count} items");

        var prefix = time.HasOpenEnd ? Loc.T("от ", "at least ") : time.IsApproximate ? "≈ " : "";
        _text.Text = $"{count}, {Loc.T("всего", "total")} {prefix}{DurationText.FormatWithUnits(time.Value)}";

        _imageDuration.IsVisible = images.Length > 1;

        if (images.Length > 1)
        {
            var first = images[0].Model.Duration;
            Duration.Value = images.All(item => item.Model.Duration == first) ? first : null;
        }
    }

    /// <summary>
    /// Writes the duration being typed.
    /// </summary>
    public void Commit() => Duration.Commit();
}
