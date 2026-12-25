using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Views.Spelling;
using SIQuester.ViewModel;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows a content item: a text field, a picture, a sound, a video or an HTML page.
/// </summary>
/// <remarks>
/// The control is built in code because the user's packages contain hundreds of pictures.
/// Badges are created only when they are needed, buttons appear when the pointer is over the item.
/// </remarks>
internal sealed class ContentItemView : Border, ICommitEditor
{
    /// <summary>
    /// Width of a text while there is enough space: short texts must be easy to notice and to click.
    /// </summary>
    private const double TextWidth = 280;

    private const double HandleWidth = 9;

    private enum Shape
    {
        Text,

        /// <summary>
        /// Picture with a caption.
        /// </summary>
        Tile,

        /// <summary>
        /// Icon and name in a single line.
        /// </summary>
        Line
    }

    private readonly ContentItemsView _list;
    private readonly ContentBadges _badges = new();

    private Shape _shape;
    private int _number;
    private bool _isSelected;

    /// <summary>
    /// Owner of the shown file: an item of the package storage, or the content item itself for external links.
    /// </summary>
    private MediaOwnerViewModel? _media;

    private CommitTextBox? _textBox;
    private MediaTile? _tile;
    private Panel? _actionsHost;
    private Button? _removeButton;

    public ContentItemViewModel Item { get; }

    /// <summary>
    /// Is the item a part of a timeline: a sequence of media items.
    /// </summary>
    public bool IsFrame { get; private set; }

    /// <summary>
    /// Width which the item takes while there is enough space.
    /// </summary>
    public double PreferredWidth => _shape == Shape.Text ? TextWidth : 0;

    /// <summary>
    /// Is the item played together with the next one.
    /// </summary>
    public bool IsJoined => !Item.Model.WaitForFinish;

    /// <summary>
    /// The item refers to a file which is absent in the package.
    /// </summary>
    public bool IsMissing { get; private set; }

    /// <summary>
    /// Text field of a text item.
    /// </summary>
    public TextBox? TextBox => _textBox;

    /// <summary>
    /// Picture or its replacement. Null for texts and for items shown in a single line.
    /// </summary>
    public MediaTile? Tile => _tile;

    /// <summary>
    /// Shown picture.
    /// </summary>
    public MediaImage? Image => _tile?.Image;

    /// <summary>
    /// Duration editor. Null when the item has no duration.
    /// </summary>
    public DurationBadge? Duration => _badges.Duration;

    /// <summary>
    /// Message shown near the item, or null if there are no problems.
    /// </summary>
    public string? Warning { get; private set; }

    /// <summary>
    /// Is the item included in the selection of the list.
    /// </summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;

            if (value)
            {
                this.WithResource(BorderBrushProperty, "ContentItemActiveBorderBrush");
            }
            else
            {
                this.ClearBrush(BorderBrushProperty);
            }
        }
    }

    public ContentItemView(ContentItemsView list, ContentItemViewModel item)
    {
        _list = list;
        Item = item;

        Focusable = true;
        FocusAdorner = null;
        BorderThickness = new Thickness(2);
        BorderBrush = Brushes.Transparent;
        CornerRadius = new CornerRadius(4);

        this.WithResource(BackgroundProperty, "ContentItemBrush");

        _badges.DurationEntered += value => _list.OnDurationEntered(Item, value);
        _badges.DurationCompleted += () => EditorActivation.Focus(this);
    }

    #region State

    /// <summary>
    /// Shows the item.
    /// </summary>
    /// <param name="number">Number of the item in the timeline. Zero if it is not a part of a timeline.</param>
    /// <param name="isTabStop">Can the item be reached by the Tab key.</param>
    public void Update(int number, bool isTabStop)
    {
        var isFrame = number > 0;
        var shape = GetShape(isFrame);
        IsTabStop = isTabStop && shape != Shape.Text;

        if (Child == null || shape != _shape || isFrame != IsFrame)
        {
            (_shape, IsFrame, _number) = (shape, isFrame, number);
            FindMedia();
            Build();
        }
        else if (_number != number)
        {
            _number = number;
            UpdateBadges();
        }
    }

    private Shape GetShape(bool isFrame)
    {
        if (Item.Model.Type == ContentTypes.Text)
        {
            return Shape.Text;
        }

        if (!Item.IsExpanded || !ContentOperations.IsMedia(Item.Model.Type))
        {
            return Shape.Line;
        }

        return isFrame || Item.Model.Type is ContentTypes.Image or ContentTypes.Video ? Shape.Tile : Shape.Line;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        Item.PropertyChanged += Item_PropertyChanged;
        Item.Model.PropertyChanged += Model_PropertyChanged;

        if (_media != null)
        {
            _media.PropertyChanged += Media_PropertyChanged;
        }

        // Both the package and the state of the file could change while the item was not shown
        Refresh();
        ShowMedia();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Item.PropertyChanged -= Item_PropertyChanged;
        Item.Model.PropertyChanged -= Model_PropertyChanged;

        if (_media != null)
        {
            _media.PropertyChanged -= Media_PropertyChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ContentItemViewModel.IsExpanded))
        {
            _list.ScheduleSync();
        }
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Item.Model.Type) or nameof(Item.Model.IsRef) || (e.PropertyName == nameof(Item.Model.Value) && _shape != Shape.Text))
        {
            Child = null;
            _list.ScheduleSync();
            return;
        }

        UpdateBadges();
        _list.OnItemChanged();
    }

    private void Media_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(ShowMedia); // Files are loaded by background threads

    /// <summary>
    /// Finds the file again: it could be added, renamed or removed.
    /// </summary>
    public void Refresh()
    {
        if (Child != null && FindMedia())
        {
            Build();
        }
    }

    /// <summary>
    /// Finds the shown file.
    /// </summary>
    /// <returns>Has anything been changed.</returns>
    private bool FindMedia()
    {
        var media = ContentOperations.FindMedia(Item);
        var isMissing = media == null && ContentOperations.IsMedia(Item.Model.Type);

        if (media == _media && isMissing == IsMissing)
        {
            return false;
        }

        if (_media != null)
        {
            _media.PropertyChanged -= Media_PropertyChanged;
        }

        (_media, IsMissing) = (media, isMissing);

        if (_media != null && TopLevel.GetTopLevel(this) != null)
        {
            _media.PropertyChanged += Media_PropertyChanged;
        }

        return true;
    }

    #endregion

    #region Building

    private void Build()
    {
        Commit();
        (_textBox, _tile, _actionsHost, _removeButton) = (null, null, null, null);
        (_badges.Parent as Panel)?.Children.Remove(_badges);

        var hasFocus = IsKeyboardFocusWithin;

        Child = _shape switch
        {
            Shape.Text => CreateText(),
            Shape.Tile => CreateTile(),
            _ => CreateLine()
        };

        ShowMedia();

        if (hasFocus)
        {
            EditorActivation.Focus(this);
        }
    }

    private Control CreateText()
    {
        _textBox = new CommitTextBox { Classes = { "framed" }, AcceptsReturn = true, PlaceholderText = _list.Placeholder, VerticalAlignment = VerticalAlignment.Center };
        _textBox.Connect(Item.Model, nameof(Item.Model.Value), () => Item.Model.Value, text => Item.Model.Value = text);
        _textBox.AddHandler(KeyDownEvent, OnTextKeyDown, RoutingStrategies.Tunnel);
        SpellCheck.SetKind(_textBox, _list.IsTopLevel ? SpellingKind.Text : SpellingKind.Title); // An answer option is a title

        // The left edge is a handle: texts cannot be dragged by the text field
        var handle = new Border { Width = HandleWidth, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeAll) }
            .WithToolTip(Loc.T("Перетащите, чтобы переместить. Правая кнопка — меню", "Drag to move. Right click opens the menu"));

        _actionsHost = new Panel { Width = _list.IsTopLevel ? 18 : 4 };
        _badges.Margin = default;

        DockPanel.SetDock(handle, Dock.Left);
        DockPanel.SetDock(_badges, Dock.Left);
        DockPanel.SetDock(_actionsHost, Dock.Right);

        return new DockPanel { Children = { handle, _badges, _actionsHost, _textBox } };
    }

    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        if (_list.Keyboard.OnTextKeyDown(this, e))
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// Creates a picture with a caption: number, duration and other badges.
    /// </summary>
    private Control CreateTile()
    {
        _tile = new MediaTile(Item.Model, _media, IsFrame, _list.ImageSize, () => _list.Preview(Item), () => _list.ReplaceFile(Item));
        _actionsHost = _tile;
        _badges.Margin = new Thickness(3, 2);

        return new StackPanel { Children = { _tile, _badges } };
    }

    /// <summary>
    /// Creates a line with an icon and a name.
    /// </summary>
    private Control CreateLine()
    {
        var type = Item.Model.Type;

        var icon = EditorUi.CreateIcon(GetIcon(type), 18);
        icon.Margin = new Thickness(6, 5, 4, 5);

        var name = new TextBlock
        {
            Text = ContentOperations.IsMedia(type) ? Item.Model.Value : $"{type}: {Item.Model.Value}",
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0, 8, 0)
        }.WithResource(TextBlock.ForegroundProperty, "WindowForegroundBrush");

        _actionsHost = new Panel { Width = 20 };
        _badges.Margin = new Thickness(0, 3);

        var line = new DockPanel();
        Add(icon, Dock.Left);

        if (!IsMissing && type is ContentTypes.Audio or ContentTypes.Video)
        {
            Add(EditorUi.CreateButton("app_play", Strings.Start, () => _list.Preview(Item), 14, "AccentBrush"), Dock.Left);
        }

        Add(_actionsHost, Dock.Right);

        if (IsMissing)
        {
            var replace = EditorUi.CreateTextButton(Loc.T("Заменить…", "Replace…"), () => _list.ReplaceFile(Item), "mac_folder", "WarningBrush");
            replace.VerticalAlignment = VerticalAlignment.Center;
            Add(replace, Dock.Right);
        }

        Add(_badges, Dock.Right);
        line.Children.Add(name);
        return line;

        void Add(Control control, Dock dock)
        {
            DockPanel.SetDock(control, dock);
            line.Children.Add(control);
        }
    }

    /// <summary>
    /// Gets a name of an icon for the content type.
    /// </summary>
    internal static string GetIcon(string type) => type switch
    {
        ContentTypes.Text => "app_text",
        ContentTypes.Image => "app_image",
        ContentTypes.Audio => "app_audio",
        ContentTypes.Video => "app_video",
        ContentTypes.Html => "app_html",
        _ => "app_warning"
    };

    private void ShowMedia()
    {
        // The first request starts loading. Limits of the file size are also checked at that moment
        if (Item.IsExpanded)
        {
            _ = _media?.MediaSource;
        }

        _tile?.Update();
        UpdateBadges();
    }

    #endregion

    #region Badges

    private void UpdateBadges()
    {
        Warning = GetWarning();

        // A tile tells about its missing file itself
        var isWarningShown = Warning != null && !(IsMissing && _shape == Shape.Tile);

        _badges.Update(Item.Model, _shape == Shape.Tile ? _number : 0, IsFrame, _list.IsTopLevel, isWarningShown ? Warning : null);
        UpdateName();
    }

    private string? GetWarning()
    {
        var model = Item.Model;

        if (IsMissing)
        {
            return $"{Loc.T("В пакете нет файла", "There is no such file in the package")}: {model.Value}";
        }

        var placementWarning = ContentOperations.GetPlacements(model.Type).Contains(model.Placement)
            ? null
            : string.Format(Loc.T("Элемент «{0}» с размещением «{1}» не воспроизводится в игре", "Item “{0}” with placement “{1}” is not played by the game"), model.Type, model.Placement);

        // The extension of a link cannot be checked: addresses contain parameters
        var mediaWarning = model.IsRef ? _media?.ErrorMessage : null;

        return (placementWarning, mediaWarning) switch
        {
            (null, _) => mediaWarning,
            (_, null) => placementWarning,
            _ => $"{placementWarning}{Environment.NewLine}{mediaWarning}"
        };
    }

    /// <summary>
    /// Describes the item for a tooltip and assistive technologies.
    /// </summary>
    private void UpdateName()
    {
        var model = Item.Model;

        if (_shape == Shape.Text)
        {
            AutomationProperties.SetName(this, model.Value);
            return;
        }

        var type = OptionLists.GetName(OptionLists.MediaTypes, model.Type);
        var number = _number > 0 ? $" {_number}" : "";
        var duration = model.Duration > TimeSpan.Zero ? $", {DurationText.FormatWithUnits(model.Duration)}" : "";
        AutomationProperties.SetName(this, $"{type}{number}: {model.Value}{duration}");

        if (_tile != null)
        {
            var length = _media?.MediaSource?.StreamLength ?? 0;

            ToolTip.SetTip(
                _tile,
                IsMissing ? $"{Warning}{Environment.NewLine}{Loc.T("Щёлкните дважды, чтобы выбрать другой файл", "Double click to select another file")}"
                : length > 0 ? $"{model.Value}{Environment.NewLine}{FileSize.Format(length)}"
                : model.Value);
        }
    }

    #endregion

    #region Actions

    /// <summary>
    /// Starts editing of the duration.
    /// </summary>
    /// <param name="text">Initial text. By default the current duration is selected.</param>
    public void EditDuration(string? text = null)
    {
        if (_list.IsTopLevel)
        {
            _badges.EditDuration(Item.Model.Duration, text);
            UpdateBadges();
        }
    }

    /// <summary>
    /// Moves the focus to the main editor of the item.
    /// </summary>
    public void FocusEditor()
    {
        if (_textBox != null)
        {
            _textBox.Focus();
            _textBox.CaretIndex = _textBox.Text?.Length ?? 0;
        }
        else
        {
            Focus();
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);

        // An answer option has its own button
        if (_actionsHost == null || !_list.IsTopLevel || !_list.CanRemove(Item))
        {
            return;
        }

        if (_removeButton == null)
        {
            _removeButton = EditorUi.CreateButton("app_delete", Strings.Delete, () => _list.RemoveItem(Item), 8);
            _removeButton.HorizontalAlignment = HorizontalAlignment.Right;

            if (_shape == Shape.Tile)
            {
                // The button must be visible over any picture
                _removeButton.VerticalAlignment = VerticalAlignment.Top;
                _removeButton.Margin = new Thickness(3);
                _removeButton.WithResource(Button.BackgroundProperty, "ContentItemBrush");
            }

            _actionsHost.Children.Add(_removeButton);
        }

        _removeButton.IsVisible = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (_removeButton != null)
        {
            _removeButton.IsVisible = false;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _list.OnItemPressed(this, e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _list.OnItemReleased(this, e);
        base.OnPointerReleased(e);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _list.OnItemFocused(this, e);
    }

    /// <inheritdoc />
    public void Commit()
    {
        _textBox?.Commit();
        _badges.Commit();
    }

    #endregion
}
