using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows a film in the list: frames, answers and the poster.
/// </summary>
internal sealed partial class FilmRow : UserControl
{
    private FilmViewModel? Film => DataContext as FilmViewModel;

    private FilmListView? List => this.FindAncestor<FilmListView>();

    public FilmRow()
    {
        InitializeComponent();

        openButton.Click += (_, _) => Execute(film => List?.Open(film));
        removeButton.Click += (_, _) => Execute(film => List?.Remove(film));
        strip.FramePressed += frame => Execute(film => List?.SelectFrame(film, frame));
        strip.FrameOpened += _ => List?.Enlarge();

        answers.AddHandler(KeyDownEvent, OnAnswersKeyDown, RoutingStrategies.Tunnel);
        answers.GotFocus += (_, _) => Execute(film => List?.Select(film));
    }

    private void Execute(Action<FilmViewModel> action)
    {
        if (Film is { } film)
        {
            action(film);
        }
    }

    /// <summary>
    /// Titles are typed one after another as in a table.
    /// </summary>
    private void OnAnswersKeyDown(object? sender, KeyEventArgs e)
    {
        var offset = (e.Key, e.KeyModifiers) switch
        {
            (Key.Enter or Key.Down, KeyModifiers.None) => 1,
            (Key.Enter, KeyModifiers.Shift) or (Key.Up, KeyModifiers.None) => -1,
            _ => 0
        };

        if (offset != 0)
        {
            e.Handled = true;
            Execute(film => List?.FocusAnswers(film, offset));
        }
    }

    /// <summary>
    /// Starts typing of the title.
    /// </summary>
    public void FocusAnswers()
    {
        answers.Focus();
        answers.SelectAll();
    }
}
