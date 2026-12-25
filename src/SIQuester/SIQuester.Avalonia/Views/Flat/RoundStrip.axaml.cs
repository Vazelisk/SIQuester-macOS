using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SIPackages.Core;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Names of rounds above the tiles. Shown when the package does not fit into the window: a click or an item dragged over a name shows the round.
/// </summary>
public sealed partial class RoundStrip : UserControl
{
    private RoundViewModel? _current;

    public RoundStrip() => InitializeComponent();

    /// <summary>
    /// Raised when a round must be shown.
    /// </summary>
    internal event Action<RoundViewModel>? RoundRequested;

    /// <summary>
    /// Round tabs from left to right.
    /// </summary>
    internal IEnumerable<Button> Tabs => tabs.Children.OfType<Button>();

    /// <summary>
    /// Shows actual names of rounds.
    /// </summary>
    internal void Update(IReadOnlyList<RoundViewModel> rounds)
    {
        while (tabs.Children.Count > rounds.Count)
        {
            tabs.Children.RemoveAt(tabs.Children.Count - 1);
        }

        while (tabs.Children.Count < rounds.Count)
        {
            var button = new Button { Classes = { "roundTab" }, Content = new TextBlock { MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis } };
            button.Click += (_, _) => RoundRequested?.Invoke((RoundViewModel)button.Tag!);
            tabs.Children.Add(button);
        }

        for (var i = 0; i < rounds.Count; i++)
        {
            var (button, round) = ((Button)tabs.Children[i], rounds[i]);
            var name = string.IsNullOrWhiteSpace(round.Model.Name) ? $"{SIQuester.Properties.Resources.Round} {i + 1}" : round.Model.Name;

            button.Tag = round;
            ((TextBlock)button.Content!).Text = name;
            button.Classes.Set("final", round.Model.Type == RoundTypes.Final);
        }

        ShowCurrent();
    }

    /// <summary>
    /// Marks the round which is shown at the top of the tiles.
    /// </summary>
    internal void SetCurrent(RoundViewModel? round)
    {
        if (_current != round)
        {
            _current = round;
            ShowCurrent();
        }
    }

    private void ShowCurrent()
    {
        foreach (var tab in Tabs)
        {
            var isCurrent = tab.Tag == _current;

            if (isCurrent && !tab.Classes.Contains("current"))
            {
                tab.BringIntoView();
            }

            tab.Classes.Set("current", isCurrent);
        }
    }

    /// <summary>
    /// Finds the tab at the point.
    /// </summary>
    /// <returns>Round and the tab area in the coordinates of the strip.</returns>
    internal (RoundViewModel Round, Rect Area)? GetTab(Point point)
    {
        foreach (var tab in Tabs)
        {
            if (tab.TranslatePoint(default, this) is { } position && new Rect(position, tab.Bounds.Size) is var area && area.Contains(point))
            {
                return ((RoundViewModel)tab.Tag!, area);
            }
        }

        return null;
    }
}
