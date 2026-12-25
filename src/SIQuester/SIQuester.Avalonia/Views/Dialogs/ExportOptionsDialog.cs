using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Export;
using System.Text;
using Orientation = Avalonia.Layout.Orientation;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Describes selected export options.
/// </summary>
public sealed record ExportOptions(int FormatIndex, string FormatName, string Extension, Encoding Encoding, bool OpenAfterSaving);

/// <summary>
/// Asks for the export format, text encoding and whether the file must be opened.
/// </summary>
/// <remarks>
/// These options are a part of the "Save" dialog in Windows. The system dialog of macOS cannot be extended, so they are requested before it.
/// </remarks>
public sealed class ExportOptionsDialog : Window
{
    /// <summary>
    /// Encodings used for Russian texts. The first one is the default.
    /// </summary>
    internal static readonly IReadOnlyList<(int CodePage, string Title)> Encodings =
    [
        (65001, "UTF-8"),
        (1251, "Windows-1251"),
        (1200, "UTF-16"),
        (20866, "KOI8-R"),
        (866, "DOS (CP866)"),
        (10007, "Mac Cyrillic"),
    ];

    private const string TextExtension = "txt";
    private const string XpsExtension = "xps";
    private const string PdfExtension = "pdf";

    // Last choice is used as a default one until the editor is closed
    private static int _lastFormat;
    private static int _lastEncoding;
    private static bool _lastOpen;

    private readonly IReadOnlyList<(string Name, string Extension)> _formats;
    private readonly ListBox _formatList;
    private readonly ComboBox _encodingBox;
    private readonly CheckBox _openBox;
    private ExportOptions? _result;

    public ExportOptionsDialog(string title, IReadOnlyDictionary<string, string> formats)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // XPS is a Windows format: PDF is created instead of it
        _formats = [.. formats.Select(format => format.Value == XpsExtension ? (PackageExporter.PdfFilesTitle, PdfExtension) : (format.Key, format.Value))];

        _formatList = new ListBox
        {
            ItemsSource = _formats.Select(format => $"{format.Name} (*.{format.Extension})").ToArray(),
            SelectedIndex = Math.Min(_lastFormat, _formats.Count - 1),
            SelectionMode = SelectionMode.AlwaysSelected,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
        };

        _formatList.Bind(BorderBrushProperty, this.GetResourceObservable("InputBorderBrush"));
        _formatList.DoubleTapped += (_, _) => Accept();

        // The list processes Enter itself, so the default button would not get it
        _formatList.AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Accept();
                }
            },
            RoutingStrategies.Tunnel);

        _encodingBox = new ComboBox
        {
            ItemsSource = Encodings.Select(encoding => encoding.Title).ToArray(),
            SelectedIndex = _lastEncoding,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        _openBox = new CheckBox { Content = Properties.Resources.OpenFileAfterSaving, IsChecked = _lastOpen };

        var encodingPanel = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
        };

        var encodingLabel = new TextBlock { Text = Properties.Resources.Encoding, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };

        var encodingHint = new TextBlock
        {
            Classes = { "hint" },
            Margin = new Thickness(0, 4, 0, 0),
            Text = Loc.T("Символы, которых нет в выбранной кодировке, будут заменены на «?»", "Characters which do not exist in the encoding will be replaced by \"?\""),
        };

        Grid.SetColumn(_encodingBox, 1);
        Grid.SetRow(encodingHint, 1);
        Grid.SetColumnSpan(encodingHint, 2);
        encodingPanel.Children.AddRange([encodingLabel, _encodingBox, encodingHint]);

        void update()
        {
            // Other formats have a fixed encoding
            encodingPanel.IsEnabled = _formatList.SelectedIndex >= 0 && _formats[_formatList.SelectedIndex].Extension == TextExtension;
            encodingPanel.Opacity = encodingPanel.IsEnabled ? 1 : 0.5;
            encodingHint.Opacity = encodingPanel.IsEnabled && !IsUnicode(_encodingBox.SelectedIndex) ? 1 : 0;
        }

        _formatList.SelectionChanged += (_, _) => update();
        _encodingBox.SelectionChanged += (_, _) => update();
        update();

        var accept = new Button { Content = Loc.T("Далее…", "Next…"), MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true, Classes = { "accent" } };
        var cancel = new Button { Content = Properties.Resources.Cancel, MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };

        accept.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = Loc.T("Формат файла", "File format") },
                _formatList,
                encodingPanel,
                _openBox,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 6, 0, 0),
                    Children = { cancel, accept }
                }
            }
        };
    }

    private static bool IsUnicode(int index) => index >= 0 && Encodings[index].CodePage is 65001 or 1200;

    private void Accept()
    {
        if (_formatList.SelectedIndex < 0)
        {
            return;
        }

        (_lastFormat, _lastEncoding, _lastOpen) = (_formatList.SelectedIndex, Math.Max(0, _encodingBox.SelectedIndex), _openBox.IsChecked == true);

        var (name, extension) = _formats[_lastFormat];
        var encoding = extension == TextExtension ? Encoding.GetEncoding(Encodings[_lastEncoding].CodePage) : Encoding.UTF8;

        _result = new ExportOptions(_lastFormat, name, extension, encoding, _lastOpen);
        Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        (_formatList.ContainerFromIndex(Math.Max(0, _formatList.SelectedIndex)) ?? _formatList).Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // The menu of the main window is not available here
        if (!e.Handled && PlatformKeys.Command(Key.W).Matches(e))
        {
            e.Handled = true;
            Close();
        }
    }

    /// <summary>
    /// Shows the dialog. Returns null if it has been cancelled.
    /// </summary>
    public static async Task<ExportOptions?> ShowAsync(Window? owner, string title, IReadOnlyDictionary<string, string> formats)
    {
        var dialog = new ExportOptionsDialog(title, formats);
        await dialog.ShowModalAsync(owner);
        return dialog._result;
    }
}
