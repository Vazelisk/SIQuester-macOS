using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Films;

/// <summary>
/// Selects a film and its titles which become right answers.
/// </summary>
internal sealed partial class FilmSearchWindow : ToolWindow
{
    private readonly FilmSearchViewModel _viewModel;

    protected override TextBox? SearchBox => query;

    protected override Button? DefaultButton => applyButton;

    /// <summary>
    /// Window which is opened at the moment.
    /// </summary>
    private static FilmSearchWindow? _opened;

    /// <summary>
    /// Directory of films. Replaced in tests.
    /// </summary>
    internal static IFilmDirectory Directory { get; set; } = WikidataClient.Default;

    public FilmSearchWindow(FilmSearchViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;

        query.KeyDown += OnQueryKeyDown;
        searchButton.Click += (_, _) => Search();
        applyButton.Click += (_, _) => Apply();
        closeButton.Click += (_, _) => Close();
        films.DoubleTapped += (_, e) => ApplyFilm((e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext);
    }

    /// <summary>
    /// Finds a film and gets its titles.
    /// </summary>
    /// <param name="owner">Window which is blocked during the search.</param>
    /// <param name="answers">Existing answers.</param>
    /// <param name="language">Language of the package.</param>
    /// <param name="query">Text to search for. By default, it is the first answer.</param>
    /// <param name="prepare">Prepares the window.</param>
    /// <returns>All answers which the question must have or null if the user has refused.</returns>
    public static async Task<IReadOnlyList<string>?> AskAsync(Window? owner, IReadOnlyList<string> answers, string? language, string? query = null, Action<FilmSearchWindow>? prepare = null)
    {
        if (_opened != null)
        {
            _opened.Activate(); // The owner is not always blocked, see ShowModalAsync
            return null;
        }

        var viewModel = new FilmSearchViewModel(Directory, answers, language, query);
        var window = _opened = new FilmSearchWindow(viewModel);
        owner?.Closed += OnOwnerClosed;

        try
        {
            prepare?.Invoke(window);
            window.Place(owner, false);
            await window.ShowModalAsync(owner);
            return viewModel.Result;
        }
        finally
        {
            _opened = null;
            owner?.Closed -= OnOwnerClosed;
        }

        void OnOwnerClosed(object? sender, EventArgs e) => window.Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        query.Focus();
        query.SelectAll();
        Search();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _viewModel.Cancel();
    }

    /// <inheritdoc />
    protected override void FocusContent() => query.Focus();

    private async void Search()
    {
        try
        {
            var selection = (query.SelectionStart, query.SelectionEnd, query.CaretIndex);
            await _viewModel.SearchAsync();

            if (query.IsKeyboardFocusWithin && selection != (query.SelectionStart, query.SelectionEnd, query.CaretIndex))
            {
                return; // The user is correcting the title
            }

            // The next Enter accepts the first film. If the user has already gone to another control, he is not disturbed
            if (_viewModel.SelectedFilm is { } film && _viewModel.FoundQuery == _viewModel.Query && (query.IsKeyboardFocusWithin || searchButton.IsKeyboardFocusWithin))
            {
                films.FocusRow(film);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            e.Handled = true;

            if (_viewModel.FoundQuery == _viewModel.Query && _viewModel.SelectedFilm is { } film)
            {
                films.FocusRow(film);
            }
            else
            {
                Search();
            }
        }
        else if (e is { Key: Key.Down, KeyModifiers: KeyModifiers.None } && _viewModel.SelectedFilm is { } film)
        {
            e.Handled = true;
            films.FocusRow(film);
        }
    }

    private void ApplyFilm(object? row)
    {
        if (row is FilmRow && _viewModel.CanApply)
        {
            Apply();
        }
    }

    private void Apply()
    {
        _viewModel.Apply();
        Close();
    }
}
