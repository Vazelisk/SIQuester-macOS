using Avalonia.Controls;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Side panel of a document: authors, sources, media files and statistics.
/// </summary>
/// <remarks>
/// Indexes of the tabs are used by the view model, see <see cref="QDocument.SideIndex" />.
/// </remarks>
public sealed partial class SidePanelView : UserControl
{
    private readonly Dictionary<int, Control> _views = [];
    private QDocument? _document;

    /// <summary>
    /// Document of the created tabs. The panel is disconnected from the document while it is closed, but its tabs keep their state.
    /// </summary>
    private QDocument? _viewsDocument;

    public SidePanelView()
    {
        InitializeComponent();
        closeButton.Click += (_, _) => _document?.IsSideOpened = false;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_document != null)
        {
            _document.PropertyChanged -= Document_PropertyChanged;
        }

        if (DataContext is QDocument document && _viewsDocument != document)
        {
            _viewsDocument = document;
            _views.Clear();
        }

        _document = DataContext as QDocument;

        if (_document != null)
        {
            _document.PropertyChanged += Document_PropertyChanged;
            ShowTab();
        }
        else
        {
            content.Child = null;
        }
    }

    private void Document_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QDocument.SideIndex))
        {
            ShowTab();
        }
    }

    /// <summary>
    /// Shows the selected tab. Tabs are created when they are opened for the first time, hidden tabs do not follow the document.
    /// </summary>
    private void ShowTab()
    {
        if (_document is not { } document)
        {
            return;
        }

        if (!_views.TryGetValue(document.SideIndex, out var view))
        {
            _views[document.SideIndex] = view = CreateView(document, document.SideIndex);
        }

        var hadFocus = content.IsKeyboardFocusWithin;
        title.Text = (view.DataContext as WorkspaceViewModel)?.Header;
        content.Child = view;

        // The focus disappears together with the previous tab, for example after a click on a warning about an unused file
        if (hadFocus && view is MediaStorageView media)
        {
            media.FocusList();
        }
    }

    private static Control CreateView(QDocument document, int index) => index switch
    {
        1 => new TextsStorageView { DataContext = document.Sources },
        2 => new MediaStorageView { DataContext = document.Images },
        3 => new MediaStorageView { DataContext = document.Audio },
        4 => new MediaStorageView { DataContext = document.Video },
        5 => new MediaStorageView { DataContext = document.Html },
        6 => new StatisticsView { DataContext = document.Statistics },
        _ => new TextsStorageView { DataContext = document.Authors },
    };

    /// <summary>
    /// Adds files pasted while the panel has the focus.
    /// </summary>
    /// <returns>False if the opened tab does not contain files.</returns>
    internal bool PasteFiles(IReadOnlyList<string> files)
    {
        if (content.Child is not MediaStorageView media)
        {
            return false;
        }

        media.AddFiles(files);
        return true;
    }

    /// <summary>
    /// Deletes selected items of the opened tab. Called when the Delete key is pressed while the panel has the focus.
    /// </summary>
    internal void DeleteSelected()
    {
        switch (content.Child)
        {
            case MediaStorageView media:
                media.DeleteSelection();
                break;

            case TextsStorageView texts:
                texts.DeleteSelected();
                break;
        }
    }
}
