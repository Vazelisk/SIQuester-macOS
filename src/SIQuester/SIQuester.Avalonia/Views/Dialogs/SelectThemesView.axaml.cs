using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Export;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using System.Globalization;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Allows to select themes for a new package.
/// </summary>
public sealed partial class SelectThemesView : UserControl
{
    private QDocument? _document;
    private ThemeSelection? _selection;
    private CancellationTokenSource? _creation;

    public SelectThemesView()
    {
        InitializeComponent();
        root.DataContext = null;

        allButton.Click += (_, _) => _selection?.SelectAll(true);
        noneButton.Click += (_, _) => _selection?.SelectAll(false);

        rangeButton.Click += (_, _) => SelectRange();
        createButton.Click += OnCreate;

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void SelectRange()
    {
        fromBox.Commit();
        toBox.Commit();
        _selection?.SelectRange(fromBox.Value, toBox.Value);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        _document = DocumentDialog.FindDocument(DataContext);
        _selection = _document != null ? new ThemeSelection(_document) : null;
        root.DataContext = _selection;
        toBox.Value = _selection?.Total ?? 1;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => allButton.Focus(), DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        // The dialog can be closed while themes are being copied
        _creation?.Cancel();
    }

    /// <summary>
    /// Enter creates the package although check boxes process this key themselves. In fields of the range it selects themes.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is not { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            return;
        }

        if (fromBox.IsKeyboardFocusWithin || toBox.IsKeyboardFocusWithin)
        {
            SelectRange();
            e.Handled = true;
        }
        else if ((e.Source as Visual).FindAncestor<CheckBox>() != null)
        {
            OnCreate(this, e);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!e.Handled && e.Key == Key.Escape)
        {
            (DataContext as SelectThemesViewModel)?.Close.Execute(null);
            e.Handled = true;
        }
    }

    private async void OnCreate(object? sender, RoutedEventArgs e)
    {
        if (_document is not { } document || _selection is not { HasSelection: true } selection || DataContext is not SelectThemesViewModel viewModel || App.Current is not { } app)
        {
            return;
        }

        var themes = selection.SelectedThemes;
        IsEnabled = false;
        ShowProgress(0, themes.Count);

        using var creation = _creation = new CancellationTokenSource();

        try
        {
            var newDocument = await ThemePackageBuilder.CreateAsync(
                document,
                themes,
                selection.KeepRounds,
                app.Services.GetRequiredService<IDocumentViewModelFactory>(),
                count => ShowProgress(count, themes.Count),
                creation.Token);

            viewModel.Close.Execute(null);
            app.MainViewModel.DocList.Add(newDocument);
        }
        catch (OperationCanceledException)
        {
            // The dialog has been closed
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
        finally
        {
            _creation = null;
            progressPanel.IsVisible = false;
            summaryText.IsVisible = true;
            IsEnabled = true;
        }
    }

    /// <summary>
    /// Copying of photos can take several seconds.
    /// </summary>
    private void ShowProgress(int count, int total)
    {
        summaryText.IsVisible = false;
        progressPanel.IsVisible = true;
        progressText.Text = string.Format(CultureInfo.CurrentUICulture, Loc.T("Копирование тем: {0} из {1}", "Copying themes: {0} of {1}"), count, total);
        progressBar.Maximum = total;
        progressBar.Value = count;
    }
}
