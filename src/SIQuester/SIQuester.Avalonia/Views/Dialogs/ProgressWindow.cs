using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SIQuester.Model;
using SIQuester.Properties;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Shows indeterminate progress. Closed by code only.
/// </summary>
public sealed class ProgressWindow : Window
{
    private bool _canClose;

    public ProgressWindow()
    {
        Title = AppSettings.ProductName;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = Properties.Resources.Processing, HorizontalAlignment = HorizontalAlignment.Center },
                new ProgressBar { IsIndeterminate = true, Height = 6 },
            }
        };

        Closing += (_, e) => e.Cancel = !_canClose;
    }

    /// <summary>
    /// Closes the window.
    /// </summary>
    public void Complete()
    {
        _canClose = true;
        Close();
    }
}
