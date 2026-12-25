using Avalonia.Controls;
using SIQuester.Mac.Views.Workspaces;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Creates a package from a table.
/// </summary>
internal sealed partial class TableImportView : UserControl
{
    private readonly PageFocus _focus;
    private TableImportViewModel? _viewModel;

    public TableImportView()
    {
        InitializeComponent();
        WizardLayout.Attach(layout, splitter);
        FileDropBehavior.Attach(dropArea, paths => _viewModel?.Execute(() => _viewModel.DropAsync(paths)));
        _focus = PageFocus.Track(this, () => pasteBox.IsEffectivelyVisible ? pasteBox : preview.List);
        CreateShortcut.Attach(this);

        pasteBox.PastingFromClipboard += (_, e) =>
        {
            // Not only text: a file can be copied in Finder
            e.Handled = true;
            _viewModel?.PasteTable.Execute(null);
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }

        _viewModel = DataContext as TableImportViewModel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TableImportViewModel.HasTable))
        {
            _focus.Restore(); // The field for pasting disappears, arrows scroll the preview
        }
    }
}
