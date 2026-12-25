using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// File of the package shown in <see cref="MediaPickerWindow" />.
/// </summary>
/// <param name="File">Package file.</param>
/// <param name="UsageCount">Number of places where the file is used.</param>
internal sealed record MediaPickerItem(MediaItemViewModel File, int UsageCount)
{
    private string ContentType => CollectionNames.TryGetContentType(File.Type) ?? File.Type;

    public bool IsImage => ContentType == ContentTypes.Image;

    /// <summary>
    /// Shown instead of a picture for other types.
    /// </summary>
    public Geometry? Icon => EditorUi.GetGeometry(ContentItemView.GetIcon(ContentType));

    public string Usage => UsageCount == 0
        ? Loc.T("не используется", "not used")
        : Loc.T($"используется: {UsageCount}", $"used: {UsageCount}");
}

/// <summary>
/// Allows to select files which are already in the package.
/// </summary>
internal sealed partial class MediaPickerWindow : Window
{
    private readonly IReadOnlyList<MediaPickerItem> _items = [];

    /// <summary>
    /// Selected files in the order of their names. Empty when the window has been cancelled.
    /// </summary>
    private IReadOnlyList<MediaItemViewModel> _result = [];

    internal TextBox FilterBox => filterBox;

    internal CheckBox UnusedOnly => unusedOnly;

    internal ListBox List => list;

    /// <summary>
    /// Number of shown or selected files.
    /// </summary>
    internal string? Counter => counter.Text;

    internal Button AddButton => addButton;

    internal Button CancelButton => cancelButton;

    /// <summary>
    /// Creates an empty window. Required by the XAML infrastructure.
    /// </summary>
    public MediaPickerWindow() => InitializeComponent();

    /// <summary>
    /// Creates a window with files of the storage.
    /// </summary>
    /// <param name="document">Package.</param>
    /// <param name="storage">Files of the required type.</param>
    /// <param name="allowMultiple">Can several files be selected.</param>
    public MediaPickerWindow(QDocument document, MediaStorageViewModel storage, bool allowMultiple) : this()
    {
        Title = $"{storage.Header} — {document.FileName}";

        var usage = CountUsage(document, CollectionNames.TryGetContentType(storage.Files.FirstOrDefault()?.Type ?? ""));

        _items =
        [
            .. storage.Files
                .OrderBy(file => file.Model.Name, FileNameComparer.Instance)
                .Select(file => new MediaPickerItem(file, usage.GetValueOrDefault(file.Model.Name)))
        ];

        list.SelectionMode = allowMultiple ? SelectionMode.Multiple : SelectionMode.Single;
        list.SelectionChanged += (_, _) => UpdateCounter();
        list.DoubleTapped += (_, e) => AcceptItem(e);
        list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel); // The list handles Enter itself

        filterBox.TextChanged += (_, _) => ApplyFilter();
        filterBox.AddHandler(KeyDownEvent, OnFilterKeyDown, RoutingStrategies.Tunnel);
        unusedOnly.IsCheckedChanged += (_, _) => ApplyFilter();
        addButton.Click += (_, _) => Accept();
        cancelButton.Click += (_, _) => Close();

        EditorUi.CloseByKeys(this);
        ApplyFilter();
    }

    private static Dictionary<string, int> CountUsage(QDocument document, string? contentType) => document.Package.Rounds
        .SelectMany(round => round.Themes)
        .SelectMany(theme => theme.Questions)
        .SelectMany(question => question.Model.GetContent())
        .Where(item => item.IsRef && item.Type == contentType)
        .GroupBy(item => item.Value)
        .ToDictionary(group => group.Key, group => group.Count());

    private void ApplyFilter()
    {
        var filter = filterBox.Text?.Trim() ?? "";

        list.ItemsSource = _items
            .Where(item => item.File.Model.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .Where(item => unusedOnly.IsChecked != true || item.UsageCount == 0)
            .ToArray();

        // The first match can be added at once by Enter
        list.SelectedIndex = filter.Length > 0 && list.ItemCount > 0 ? 0 : -1;
        emptyMessage.IsVisible = list.ItemCount == 0;
        UpdateCounter();
    }

    private void UpdateCounter()
    {
        var selected = list.SelectedItems?.Count ?? 0;

        counter.Text = selected > 0
            ? $"{Loc.T("Выбрано", "Selected")}: {selected} {Loc.T("из", "of")} {list.ItemCount}"
            : $"{Loc.T("Файлов", "Files")}: {list.ItemCount}";

        addButton.IsEnabled = selected > 0;
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && list.ItemCount > 0)
        {
            list.SelectedIndex = Math.Max(0, list.SelectedIndex);
            list.ContainerFromIndex(list.SelectedIndex)?.Focus();
            e.Handled = true;
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            Accept();
            e.Handled = true;
        }
    }

    private void AcceptItem(TappedEventArgs e)
    {
        if ((e.Source as Avalonia.Visual).FindAncestor<ListBoxItem>() != null)
        {
            Accept();
        }
    }

    private void Accept()
    {
        // Selected items are stored in the order of selection, but frames must go in the order of names
        _result = [.. _items.Where(item => list.SelectedItems?.Contains(item) == true).Select(item => item.File)];

        if (_result.Count > 0)
        {
            Close();
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        filterBox.Focus();
    }

    /// <summary>
    /// Shows the window and returns selected files.
    /// </summary>
    public static async Task<IReadOnlyList<MediaItemViewModel>> ShowAsync(Window? owner, QDocument document, MediaStorageViewModel storage, bool allowMultiple)
    {
        var window = new MediaPickerWindow(document, storage, allowMultiple);
        await window.ShowModalAsync(owner);
        return window._result;
    }
}
