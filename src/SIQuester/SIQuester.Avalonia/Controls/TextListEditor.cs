using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using System.Collections.Specialized;

namespace SIQuester.Mac.Controls;

/// <summary>
/// Edits a list of strings in one line: right and wrong answers, authors, sources.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Every string has its own text field. Text is written when the field loses the focus, see <see cref="ICommitEditor" />.</item>
/// <item>Enter adds the next item, Backspace in an empty field removes it, pasted lines become separate items.</item>
/// <item>Items left empty are removed when the focus moves to another control.</item>
/// <item>The position of the edited item is reported to <see cref="ItemsViewModel{T}.CurrentPosition" />.</item>
/// <item>Links to document authors and sources ("@id") are shown by <see cref="LinkResolver" /> and are read-only.</item>
/// </list>
/// </remarks>
public sealed class TextListEditor : UserControl, ICommitEditor
{
    public static readonly StyledProperty<ItemsViewModel<string>?> ItemsProperty =
        AvaloniaProperty.Register<TextListEditor, ItemsViewModel<string>?>(nameof(Items));

    public static readonly StyledProperty<string?> PlaceholderProperty =
        AvaloniaProperty.Register<TextListEditor, string?>(nameof(Placeholder));

    public static readonly StyledProperty<bool> CanAddItemsProperty =
        AvaloniaProperty.Register<TextListEditor, bool>(nameof(CanAddItems), true);

    private readonly WrapPanel _panel = new() { Orientation = Orientation.Horizontal };
    private bool _isWriting;

    /// <summary>
    /// Editor that had the focus last. Used by commands which process selected text.
    /// </summary>
    internal static TextListEditor? LastFocused { get; private set; }

    /// <summary>
    /// Edited list.
    /// </summary>
    public ItemsViewModel<string>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>
    /// Text shown in an empty field.
    /// </summary>
    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>
    /// Can new items be added from the keyboard.
    /// </summary>
    public bool CanAddItems
    {
        get => GetValue(CanAddItemsProperty);
        set => SetValue(CanAddItemsProperty, value);
    }

    /// <summary>
    /// Provides a title for a link ("@id"). Returns null for usual texts.
    /// </summary>
    public Func<string, string?>? LinkResolver { get; set; }

    private IEnumerable<TextBox> Boxes => _panel.Children.OfType<Panel>().Select(panel => (TextBox)panel.Children[0]);

    public TextListEditor()
    {
        Content = _panel;
        Focusable = false;
        Background = Brushes.Transparent; // The whole line reacts to clicks
        AddHandler(LostFocusEvent, OnFieldLeft, RoutingStrategies.Bubble, true);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsProperty)
        {
            if (change.GetOldValue<ItemsViewModel<string>?>() is { } oldItems)
            {
                oldItems.CollectionChanged -= Items_CollectionChanged;
            }

            if (VisualRoot != null && Items is { } items)
            {
                items.CollectionChanged += Items_CollectionChanged;
            }

            Rebuild();
        }
        else if (change.Property == PlaceholderProperty)
        {
            foreach (var box in Boxes)
            {
                box.PlaceholderText = Placeholder;
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (Items is { } items)
        {
            items.CollectionChanged -= Items_CollectionChanged;
            items.CollectionChanged += Items_CollectionChanged;
            Rebuild();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        if (Items is { } items)
        {
            items.CollectionChanged -= Items_CollectionChanged;
        }

        if (LastFocused == this)
        {
            LastFocused = null;
        }
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isWriting)
        {
            return;
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Replace when e.NewItems?.Count == 1:
                ShowText(_panel.Children.ElementAtOrDefault(e.NewStartingIndex) as Panel, (string?)e.NewItems[0] ?? "");
                break;

            case NotifyCollectionChangedAction.Add when e.NewItems?.Count == 1:
                _panel.Children.Insert(e.NewStartingIndex, CreateItem((string?)e.NewItems[0] ?? ""));
                UpdateSeparators();

                // An empty string is added by the "Add" command: the user is going to type it
                if (string.IsNullOrEmpty((string?)e.NewItems[0]))
                {
                    FocusItem(e.NewStartingIndex);
                }

                break;

            case NotifyCollectionChangedAction.Remove when e.OldItems?.Count == 1 && e.OldStartingIndex < _panel.Children.Count:
                var hadFocus = _panel.Children[e.OldStartingIndex].IsKeyboardFocusWithin;
                _panel.Children.RemoveAt(e.OldStartingIndex);
                UpdateSeparators();

                if (hadFocus)
                {
                    FocusItem(Math.Max(0, e.OldStartingIndex - 1), true); // The user goes on typing after undo
                }

                break;

            default:
                Rebuild();
                break;
        }
    }

    /// <summary>
    /// Shows all items. Existing fields are used again: they were replaced every time when the editor was shown, and the old ones stayed in memory.
    /// </summary>
    private void Rebuild()
    {
        var count = 0;

        foreach (var item in Items ?? Enumerable.Empty<string>())
        {
            if (count < _panel.Children.Count)
            {
                ShowText(_panel.Children[count] as Panel, item);
            }
            else
            {
                _panel.Children.Add(CreateItem(item));
            }

            count++;
        }

        _panel.Children.RemoveRange(count, _panel.Children.Count - count);
        UpdateSeparators();
    }

    private Panel CreateItem(string text)
    {
        var box = new TextBox
        {
            Classes = { "inline" },
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = false,
            PlaceholderText = Placeholder,
            [!TextBox.FontStyleProperty] = this[!FontStyleProperty],
            [!TextBox.FontSizeProperty] = this[!FontSizeProperty],
            [!TextBox.FontFamilyProperty] = this[!FontFamilyProperty],
            [!TextBox.FontWeightProperty] = this[!FontWeightProperty],
        };

        // The field has an empty edge for its frame. The comma stands over this edge: there must be no space before it
        const double edge = 4;

        var separator = new TextBlock
        {
            Text = ",",
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(-edge, 0, 1, 3),
            Opacity = 0.7,
            IsHitTestVisible = false,
        };

        box.PropertyChanged += (_, e) =>
        {
            // The comma makes way for the visible frame
            if (e.Property == IsPointerOverProperty || e.Property == IsFocusedProperty)
            {
                separator.RenderTransform = box.IsPointerOver || box.IsFocused ? new TranslateTransform(edge, 0) : null;
            }
        };

        // Long texts are wrapped inside the available width
        Grid.SetColumn(separator, 1);
        var panel = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), VerticalAlignment = VerticalAlignment.Top, Children = { box, separator } };

        box.GotFocus += (_, _) => OnBoxFocused(panel);
        box.LostFocus += (_, _) => Write(panel);
        box.AddHandler(KeyDownEvent, (_, e) => OnBoxKeyDown(panel, e), RoutingStrategies.Tunnel);
        box.PastingFromClipboard += (_, e) => OnPasting(panel, e);

        ShowText(panel, text);
        return panel;
    }

    private static TextBox GetBox(Panel panel) => (TextBox)panel.Children[0];

    private void ShowText(Panel? panel, string text)
    {
        if (panel == null)
        {
            return;
        }

        var box = GetBox(panel);
        var link = LinkResolver?.Invoke(text);

        box.IsReadOnly = link != null;
        ToolTip.SetTip(box, link != null ? text : null);
        box.Text = link ?? text;
        box.Tag = link ?? text;
    }

    private void UpdateSeparators()
    {
        for (var i = 0; i < _panel.Children.Count; i++)
        {
            ((Panel)_panel.Children[i]).Children[1].IsVisible = i < _panel.Children.Count - 1;
        }
    }

    /// <summary>
    /// Fields are as wide as their texts, but the whole line looks like a field: a click near a text puts the caret there.
    /// </summary>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.Handled || _panel.Children.Count == 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var point = e.GetPosition(_panel);

        var closest = _panel.Children
            .OrderBy(item => Math.Max(0, Math.Max(item.Bounds.Top - point.Y, point.Y - item.Bounds.Bottom)))
            .ThenBy(item => Math.Abs(item.Bounds.Center.X - point.X))
            .First();

        FocusItem(_panel.Children.IndexOf(closest), point.X > closest.Bounds.Center.X);
        e.Handled = true;
    }

    private void OnBoxFocused(Panel panel)
    {
        LastFocused = this;
        ReportPosition(panel);
    }

    private void ReportPosition(Panel panel)
    {
        var index = _panel.Children.IndexOf(panel);

        if (Items is { } items && index > -1 && index < items.Count)
        {
            // Equal strings are not distinguished by the current item, so the position is set explicitly after it
            items.CurrentItem = items[index];
            items.CurrentPosition = index;
        }
    }

    /// <summary>
    /// Writes typed text to the list if it has been changed.
    /// </summary>
    private void Write(Panel panel)
    {
        var box = GetBox(panel);
        var text = box.Text ?? "";
        var index = _panel.Children.IndexOf(panel);

        if (box.IsReadOnly || Items is not { } items || index == -1 || index >= items.Count || text == (string?)box.Tag)
        {
            return;
        }

        box.Tag = text;
        _isWriting = true;

        try
        {
            items[index] = text;
        }
        finally
        {
            _isWriting = false;
        }

        ReportPosition(panel);
    }

    /// <inheritdoc />
    public void Commit()
    {
        foreach (var panel in _panel.Children.OfType<Panel>().ToArray())
        {
            Write(panel);
        }
    }

    private void OnFieldLeft(object? sender, FocusChangedEventArgs e)
    {
        if ((e.NewFocusedElement as Visual).FindAncestor<Visual>(visual => visual is PopupRoot or OverlayPopupHost) != null)
        {
            return; // The focus returns when the menu is closed
        }

        Dispatcher.UIThread.Post(() =>
        {
            // The focus also returns when the user comes back from another application
            if (!IsKeyboardFocusWithin && TopLevel.GetTopLevel(this) is not Window { IsActive: false })
            {
                RemoveEmptyItems();
            }
        });
    }

    /// <summary>
    /// Removes items which have been left empty, for example after Enter pressed in the last field.
    /// They must not stay in the package: when one of right answers is empty, the game accepts any answer.
    /// </summary>
    internal void RemoveEmptyItems()
    {
        if (Items is not { } items)
        {
            return;
        }

        var positions = Enumerable.Range(0, items.Count).Where(index => string.IsNullOrWhiteSpace(items[index])).Reverse().ToArray();

        if (positions.Length > 1 && items.OwnerDocument is { } document)
        {
            document.OperationsManager.RecordComplexChange(remove);
        }
        else
        {
            remove();
        }

        void remove()
        {
            foreach (var index in positions)
            {
                // A question always has a right answer, a package always has an author
                if (items.RemoveItem.CanExecute(null))
                {
                    items.RemoveAt(index);
                }
            }
        }
    }

    private void OnBoxKeyDown(Panel panel, KeyEventArgs e)
    {
        var box = GetBox(panel);
        var index = _panel.Children.IndexOf(panel);

        switch (e.Key)
        {
            case Key.Enter when e.KeyModifiers == KeyModifiers.None:
                Commit();

                if (CanAddItems && !string.IsNullOrEmpty(box.Text))
                {
                    Items?.Insert(index + 1, "");
                }

                e.Handled = true;
                break;

            case Key.Back when string.IsNullOrEmpty(box.Text) && Items is { Count: > 1 } items:
                items.RemoveAt(index);
                FocusItem(Math.Max(0, index - 1), true);
                e.Handled = true;
                break;

            case Key.Left when e.KeyModifiers == KeyModifiers.None && box.CaretIndex == 0 && box.SelectionStart == box.SelectionEnd && index > 0:
                FocusItem(index - 1, true);
                e.Handled = true;
                break;

            case Key.Right when e.KeyModifiers == KeyModifiers.None && box.CaretIndex == (box.Text?.Length ?? 0) && box.SelectionStart == box.SelectionEnd && index < _panel.Children.Count - 1:
                FocusItem(index + 1);
                e.Handled = true;
                break;
        }
    }

    private async void OnPasting(Panel panel, RoutedEventArgs e)
    {
        var box = GetBox(panel);

        if (!CanAddItems || box.IsReadOnly || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        // The event is synchronous, so the default processing is always cancelled
        e.Handled = true;

        try
        {
            var text = await clipboard.TryGetTextAsync() ?? "";
            var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (lines.Length == 0 || Items is not { } items)
            {
                return;
            }

            // " (2010)" is added to the end of a title together with its space
            if (lines.Length == 1 && text[0] == ' ' && Math.Min(box.SelectionStart, box.SelectionEnd) > 0)
            {
                lines[0] = " " + lines[0];
            }

            Commit();
            box.SelectedText = lines[0];
            var index = _panel.Children.IndexOf(panel);

            void insert()
            {
                Commit();

                foreach (var line in lines.Skip(1))
                {
                    items.Insert(++index, line);
                }
            }

            if (items.OwnerDocument is { } document)
            {
                document.OperationsManager.RecordComplexChange(insert);
            }
            else
            {
                insert();
            }

            FocusItem(index, true);
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(TextListEditor), exc.Message);
        }
    }

    /// <summary>
    /// Moves the focus to the item.
    /// </summary>
    public void FocusItem(int index, bool toEnd = false) => Dispatcher.UIThread.Post(() =>
    {
        if (_panel.Children.ElementAtOrDefault(index) is Panel panel)
        {
            var box = GetBox(panel);
            box.Focus();
            box.CaretIndex = toEnd ? box.Text?.Length ?? 0 : 0;
        }
    }, DispatcherPriority.Loaded);

    /// <summary>
    /// Gets selected text: item index, selection start and selection length.
    /// </summary>
    internal Tuple<int, int, int>? GetSelection()
    {
        if (Items is not { } items || _panel.Children.ElementAtOrDefault(items.CurrentPosition) is not Panel panel)
        {
            return null;
        }

        Commit();
        var box = GetBox(panel);
        var (start, end) = (Math.Min(box.SelectionStart, box.SelectionEnd), Math.Max(box.SelectionStart, box.SelectionEnd));
        return Tuple.Create(items.CurrentPosition, start, end - start);
    }
}
