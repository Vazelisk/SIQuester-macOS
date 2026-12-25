using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Properties;
using System.Windows.Input;
using Utils.Commands;

namespace SIQuester.ViewModel;

/// <summary>
/// Allows to select themes to form a new package.
/// </summary>
public sealed class SelectThemesViewModel : WorkspaceViewModel
{
    private readonly QDocument _document;

    public override string Header => $"{_document.Document.Package.Name}: {Resources.ThemesSelection}";

    public int Total => _document.Document.Package.Rounds.Sum(round => round.Themes.Count);

    private int _from = 1;

    public int From
    {
        get => _from;
        set
        {
            if (_from != value)
            {
                _from = value;
                OnPropertyChanged();
            }
        }
    }

    private int _to = 1;

    public int To
    {
        get => _to;
        set
        {
            if (_to != value)
            {
                _to = value;
                OnPropertyChanged();
            }
        }
    }

    public IEnumerable<SelectableTheme> Themes { get; }

    public ICommand Select { get; private set; }

    public ICommand Select2 { get; private set; }

    private readonly IDocumentViewModelFactory _documentViewModelFactory;

    public SelectThemesViewModel(QDocument document, IDocumentViewModelFactory documentViewModelFactory)
    {
        _document = document;
        _documentViewModelFactory = documentViewModelFactory;

        Themes = _document.Document.Package.Rounds
            .SelectMany(round => round.Themes)
            .Select(theme => new SelectableTheme(theme))
            .ToArray();

        Select = new SimpleCommand(Select_Executed);
        Select2 = new SimpleCommand(Select2_Executed);
    }

    private void Select_Executed(object? arg) => CreatePackage(Themes.Select(item => item.Theme).Skip(_from - 1).Take(_to - _from + 1).ToArray());

    private void Select2_Executed(object? arg) => CreatePackage(Themes.Where(item => item.IsSelected).Select(item => item.Theme).ToArray());

    /// <summary>
    /// Creates a new package from the themes. Everything they refer to (authors, sources, media) is also copied.
    /// </summary>
    private void CreatePackage(Theme[] themes)
    {
        try
        {
            var authors = _document.Document.Package.Info.Authors;
            var newDocument = SIDocument.Create(_document.Document.Package.Name, authors.Count > 0 ? authors[0] : Resources.Empty);
            newDocument.Package.CreateRound(RoundTypes.Standart, Resources.ThemesCollection);

            var targetDocument = _documentViewModelFactory.CreateViewModelFor(newDocument);

            foreach (var theme in _document.Package.Rounds.SelectMany(round => round.Themes).Where(theme => themes.Contains(theme.Model)))
            {
                var newTheme = (Theme)targetDocument.ImportItem(new InfoOwnerData(_document, theme));
                targetDocument.Package.Rounds[0].Themes.Add(new ThemeViewModel(newTheme));
            }

            OnNewItem(targetDocument);
        }
        catch (Exception exc)
        {
            _document.OnError(exc);
        }
    }
}
