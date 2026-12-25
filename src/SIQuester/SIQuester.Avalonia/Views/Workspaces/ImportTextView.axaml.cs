using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Turns a text into a package.
/// </summary>
public sealed partial class ImportTextView : UserControl
{
    private const string TextFileExtension = ".txt";

    private readonly PageFocus _focus;
    private TextImportModel? _model;

    public ImportTextView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (ImportTextViewModel viewModel) => new TextImportModel(
            viewModel,
            App.Current!.MainViewModel,
            App.Current.Services.GetRequiredService<IDocumentViewModelFactory>()));

        _focus = PageFocus.Track(this, () => _model?.IsReading == true ? readingStep.InitialControl : sourceStep.InitialControl);
        root.DataContextChanged += (_, _) => OnModelChanged();

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        root.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        root.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnModelChanged()
    {
        if (_model != null)
        {
            _model.PropertyChanged -= Model_PropertyChanged;
        }

        _model = root.DataContext as TextImportModel;

        if (_model != null)
        {
            _model.PropertyChanged += Model_PropertyChanged;
        }
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TextImportModel.IsReading))
        {
            _focus.Restore(); // The focused control belongs to the previous step
        }
    }

    /// <summary>
    /// Enter adds a line in all fields of the page, so the main action has the usual combination for texts.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != PlatformKeys.CommandModifier || _model == null)
        {
            return;
        }

        e.Handled = true;

        if (_model.IsReading)
        {
            readingStep.Go();
        }
        else
        {
            _model.Source.Start();
        }
    }

    #region Files from Finder

    private static string? GetTextFile(DragEventArgs e) => (e.DataTransfer.TryGetFiles() ?? [])
        .Select(file => file.TryGetLocalPath())
        .OfType<string>()
        .FirstOrDefault(path => Path.GetExtension(path).Equals(TextFileExtension, StringComparison.OrdinalIgnoreCase));

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        // Packages are opened by the main window
        if (GetTextFile(e) != null)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (GetTextFile(e) is { } path && _model is { } model)
        {
            e.Handled = true;

            // Posted: the drag operation must be finished before a question can be shown
            Dispatcher.UIThread.Post(() => model.OpenFile(path));
        }
    }

    #endregion
}
