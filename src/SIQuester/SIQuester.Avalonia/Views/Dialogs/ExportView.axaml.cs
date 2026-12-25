using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Export;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;
using System.Globalization;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Shows the text of a package and exports it.
/// </summary>
public sealed partial class ExportView : UserControl
{
    private const double MinimumFontSize = 10;
    private const double MaximumFontSize = 32;
    private const double FontSizeStep = 2;

    /// <summary>
    /// The last choice of the user is used until the editor is closed.
    /// </summary>
    private static bool _isDetailed;

    private readonly List<int> _matches = [];
    private ExportViewModel? _viewModel;
    private PackageTextDocument? _document;
    private int _matchIndex = -1;

    public ExportView()
    {
        InitializeComponent();

        formatBox.ItemsSource = new[] { Properties.Resources.ExportFormatsDinabank, Properties.Resources.ExportFormatsDb };

        formatBox.SelectionChanged += (_, _) =>
        {
            if (_viewModel != null && formatBox.SelectedIndex >= 0)
            {
                _viewModel.Format = (ExportFormats)formatBox.SelectedIndex;
            }
        };

        detailsBox.IsChecked = _isDetailed;

        detailsBox.IsCheckedChanged += (_, _) =>
        {
            _isDetailed = detailsBox.IsChecked == true;
            UpdateDetails();
        };

        saveButton.Click += OnSave;
        printButton.Click += OnPrint;

        searchBox.TextChanged += (_, _) => Search();
        nextMatchButton.Click += (_, _) => ShowMatch(_matchIndex + 1);
        previousMatchButton.Click += (_, _) => ShowMatch(_matchIndex - 1);
        smallerButton.Click += (_, _) => ChangeFontSize(-FontSizeStep);
        largerButton.Click += (_, _) => ChangeFontSize(FontSizeStep);

        UpdateMatchText();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as ExportViewModel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            formatBox.SelectedIndex = (int)_viewModel.Format;
        }

        UpdateFiles();
        UpdateDocument();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => formatBox.Focus(), DispatcherPriority.Loaded);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExportViewModel.Document))
        {
            UpdateDocument();
        }
    }

    private void UpdateDocument()
    {
        _document = _viewModel?.Document as PackageTextDocument;
        scroll.Offset = default;
        UpdateDetails();
    }

    private void UpdateDetails()
    {
        _document?.IsDetailed = _isDetailed;
        Search();
    }

    /// <summary>
    /// Tells about files which are saved together with the text.
    /// </summary>
    private void UpdateFiles()
    {
        var files = DocumentDialog.FindDocument(_viewModel) is { } document
            ? QuestionStatistics.Create(document, document.Package.Rounds.SelectMany(round => round.Themes))
            : default;

        filesText.Text = files.FileCount == 0
            ? ""
            : string.Format(
                CultureInfo.CurrentUICulture,
                Loc.T(
                    "Картинки, аудио и видео ({0}, {1}) сохраняются вместе с документом в папку, имя которой заканчивается на «_Media».",
                    "Pictures, audio and video ({0}, {1}) are saved together with the document to a folder whose name ends with _Media."),
                CountText.Files(files.FileCount),
                FileSize.Format(files.FileSize));
    }

    #region Search

    private void Search()
    {
        _matches.Clear();
        _matchIndex = -1;

        var text = _document?.Text ?? "";
        var searchText = searchBox.Text ?? "";

        for (var index = 0; searchText.Length > 0 && (index = text.IndexOf(searchText, index, StringComparison.OrdinalIgnoreCase)) >= 0; index += searchText.Length)
        {
            _matches.Add(index);
        }

        if (_matches.Count > 0)
        {
            ShowMatch(0);
        }
        else
        {
            documentText.ClearSelection();
            UpdateMatchText();
        }
    }

    private void ShowMatch(int index)
    {
        if (_matches.Count == 0)
        {
            return;
        }

        _matchIndex = (index + _matches.Count) % _matches.Count;
        var start = _matches[_matchIndex];
        documentText.SelectionStart = start;
        documentText.SelectionEnd = start + (searchBox.Text?.Length ?? 0);
        UpdateMatchText();

        // The new text may have not been measured yet
        Dispatcher.UIThread.Post(() =>
        {
            var line = documentText.TextLayout.HitTestTextPosition(start);
            var top = line.Top + documentText.Margin.Top;

            if (top < scroll.Offset.Y || top + line.Height > scroll.Offset.Y + scroll.Viewport.Height)
            {
                scroll.Offset = new Vector(0, Math.Max(0, top - scroll.Viewport.Height / 3));
            }
        }, DispatcherPriority.Background);
    }

    private void UpdateMatchText()
    {
        nextMatchButton.IsEnabled = previousMatchButton.IsEnabled = _matches.Count > 0;

        matchText.Text = string.IsNullOrEmpty(searchBox.Text)
            ? ""
            : _matches.Count == 0
                ? Loc.T("не найдено", "not found")
                : string.Format(CultureInfo.CurrentUICulture, Loc.T("{0} из {1}", "{0} of {1}"), _matchIndex + 1, _matches.Count);
    }

    #endregion

    private void ChangeFontSize(double change)
    {
        documentText.FontSize = Math.Clamp(documentText.FontSize + change, MinimumFontSize, MaximumFontSize);
        smallerButton.IsEnabled = documentText.FontSize > MinimumFontSize;
        largerButton.IsEnabled = documentText.FontSize < MaximumFontSize;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.F && e.KeyModifiers.IsCommand())
        {
            searchBox.Focus();
            searchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && searchBox.IsFocused)
        {
            ShowMatch(_matchIndex + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1));
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (searchBox.IsFocused && !string.IsNullOrEmpty(searchBox.Text))
            {
                searchBox.Text = "";
            }
            else
            {
                _viewModel?.Close.Execute(null);
            }

            e.Handled = true;
        }
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } viewModel || DocumentDialog.FindDocument(viewModel) is not { } document)
        {
            return;
        }

        try
        {
            if (PackageExporter.TargetSelector(document) is not { } target)
            {
                return;
            }

            ShowProgress(document, true);
            await PackageExporter.SaveAsync(viewModel, target);
            viewModel.Close.Execute(null);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
        finally
        {
            ShowProgress(document, false);
        }
    }

    /// <summary>
    /// Copying of hundreds of photos can take several seconds.
    /// </summary>
    private void ShowProgress(QDocument document, bool isSaving)
    {
        // The document must not be changed even if this page is closed before the end of the export
        document.IsProgress = isSaving;

        IsEnabled = !isSaving;
        filesText.IsVisible = !isSaving;
        progressPanel.IsVisible = isSaving;
    }

    private void OnPrint(object? sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel?.Print.Execute(null);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }
}
