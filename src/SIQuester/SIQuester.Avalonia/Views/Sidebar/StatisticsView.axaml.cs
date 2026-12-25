using Avalonia;
using Avalonia.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Shows package statistics and simple problems found in the package.
/// </summary>
public sealed partial class StatisticsView : UserControl
{
    private StatisticsViewModel? _statistics;
    private QDocument? _document;

    public StatisticsView()
    {
        InitializeComponent();

        refreshButton.Click += (_, _) => Refresh();
        removeUnusedButton.Click += (_, _) => RemoveUnusedFiles();
        copyButton.Click += (_, _) => MacClipboardService.SetText(GetText());

        validationButton.Click += (_, _) =>
        {
            if (_document is { } document)
            {
                DocumentMenus.OpenTool(document, PackageTools.OpenValidation);
            }
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (_statistics != null || DataContext is not StatisticsViewModel statistics || this.FindAncestor<SidePanelView>()?.DataContext is not QDocument document)
        {
            return;
        }

        // The view is created for one document and lives as long as it does.
        // So it is never disconnected: the statistics becomes outdated even if its tab is hidden
        (_statistics, _document) = (statistics, document);
        _statistics.PropertyChanged += Statistics_PropertyChanged;
        _statistics.Error += (_, _) => progress.IsVisible = false; // The document shows the message
        _document.OperationsManager.Changed += OnDocumentChanged;

        // The first check has been started when the statistics was created
        progress.IsVisible = _statistics.Result.Length == 0;
    }

    private void Statistics_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(StatisticsViewModel.Result):
                progress.IsVisible = false;
                outdatedText.IsVisible = false;
                break;

            case nameof(StatisticsViewModel.CheckEmptyAuthors) or nameof(StatisticsViewModel.CheckEmptySources) or nameof(StatisticsViewModel.CheckBrackets):
                progress.IsVisible = true;
                break;
        }
    }

    private void OnDocumentChanged() => outdatedText.IsVisible = true;

    private void Refresh()
    {
        if (_statistics is { } statistics)
        {
            EditCommands.Flush();
            progress.IsVisible = true;
            statistics.Create.Execute(null);
        }
    }

    private void RemoveUnusedFiles()
    {
        if (_document is { } document && MediaFileOperations.DeleteUnused(document))
        {
            Refresh();
        }
    }

    private string GetText() => _statistics is { } statistics
        ? string.Join(Environment.NewLine, [.. statistics.Warnings.Select(warning => warning.Title), "", statistics.Result]).Trim()
        : "";
}
