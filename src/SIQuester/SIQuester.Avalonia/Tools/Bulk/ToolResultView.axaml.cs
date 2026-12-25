using Avalonia.Controls;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Shows what the tool has done and allows to revert it.
/// </summary>
public sealed partial class ToolResultView : UserControl
{
    public ToolResultView()
    {
        InitializeComponent();
        undoButton.Click += (_, _) => (DataContext as PackageToolViewModel)?.Undo();
    }
}
