using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Collections.Specialized;
using Orientation = Avalonia.Layout.Orientation;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Allows to select package tags.
/// </summary>
public sealed class SelectTagsDialog : Window
{
    private const double TagWidth = 150;

    private readonly SelectTagsViewModel _viewModel;
    private readonly WrapPanel _selectedPanel;
    private readonly TextBox _input;
    private readonly List<ToggleButton> _knownTags = [];
    private bool _isAccepted;

    public SelectTagsDialog(SelectTagsViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = Properties.Resources.SetTags;
        Width = 860;
        Height = 640;
        MinWidth = 500;
        MinHeight = 400;
        CanMinimize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _input = new TextBox
        {
            Width = 220,
            VerticalAlignment = VerticalAlignment.Center,
            PlaceholderText = Loc.T("Новый тег", "New tag"),
        };

        ToolTip.SetTip(_input, Loc.T("Несколько тегов можно ввести через запятую", "Several tags can be separated by commas"));

        _input.TextChanged += (_, _) => _viewModel.NewItem = _input.Text ?? "";
        _input.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);

        var addButton = new Button
        {
            Classes = { "tool" },
            Focusable = false,
            VerticalAlignment = VerticalAlignment.Center,
            Content = CreateIcon("app_add", "IconAddBrush", 20),
        };

        ToolTip.SetTip(addButton, Properties.Resources.Add);
        addButton.Click += (_, _) => AddTypedTags();

        _selectedPanel = new WrapPanel
        {
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(3), Children = { _input, addButton } } }
        };

        var accept = new Button { Content = Properties.Resources.OK, MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true, Classes = { "accent" } };
        var cancel = new Button { Content = Properties.Resources.Cancel, MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };

        accept.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();

        Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                new ScrollViewer { Content = _selectedPanel, MaxHeight = 170, [DockPanel.DockProperty] = Dock.Top },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 12, 0, 0),
                    Children = { cancel, accept },
                    [DockPanel.DockProperty] = Dock.Bottom,
                },
                new ScrollViewer { Content = CreateGroups(), Margin = new Thickness(0, 10, 0, 0) },
            }
        };

        ((INotifyCollectionChanged)_viewModel.Items).CollectionChanged += (_, _) => UpdateTags();
        UpdateTags();
    }

    private Controls.Icon CreateIcon(string name, string brushName, double size, double strokeThickness = 0)
    {
        var icon = new Controls.Icon { Data = this.FindResource(name) as Geometry, IconSize = size, StrokeThickness = strokeThickness };
        icon.Bind(Controls.Icon.ForegroundProperty, this.GetResourceObservable(brushName));
        return icon;
    }

    private StackPanel CreateGroups()
    {
        var groups = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };

        foreach (var group in SelectTagsViewModel.TagsGroups)
        {
            var header = new Border
            {
                Padding = new Thickness(8, 4),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 8, 0, 4),
                Child = new TextBlock { Text = group.Name, FontSize = 16, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
            };

            header.Bind(Border.BackgroundProperty, this.GetResourceObservable("FlatThemeCellBrush"));

            var tags = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };

            foreach (var tag in group.Tags)
            {
                tags.Children.Add(CreateKnownTag(tag));
            }

            groups.Children.Add(header);
            groups.Children.Add(tags);
        }

        return groups;
    }

    private ToggleButton CreateKnownTag(TagsRepository.Tag tag)
    {
        var button = new ToggleButton
        {
            Tag = tag.Name,
            Content = new TextBlock { Text = tag.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis },
            Width = TagWidth,
            Margin = new Thickness(4),
            Padding = new Thickness(4, 6),
            CornerRadius = new CornerRadius(7),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };

        ToolTip.SetTip(button, tag.Name);
        AutomationProperties.SetName(button, tag.Name);

        button.Click += (_, _) => _viewModel.AddKnownItem.Execute(tag.Name);
        button.AddHandler(PointerPressedEvent, (_, e) => OnKnownTagPressed(tag.Name, e), RoutingStrategies.Tunnel);

        _knownTags.Add(button);
        return button;
    }

    /// <summary>
    /// A double click selects the tag and closes the dialog.
    /// </summary>
    private void OnKnownTagPressed(string tag, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 2)
        {
            return;
        }

        e.Handled = true;

        if (!_viewModel.Items.Contains(tag))
        {
            _viewModel.AddKnownItem.Execute(tag);
        }

        Accept();
    }

    /// <summary>
    /// Shows selected tags.
    /// </summary>
    private void UpdateTags()
    {
        // The input field is always the last
        while (_selectedPanel.Children.Count > 1)
        {
            _selectedPanel.Children.RemoveAt(0);
        }

        for (var i = 0; i < _viewModel.Items.Count; i++)
        {
            _selectedPanel.Children.Insert(i, CreateSelectedTag(_viewModel.Items[i]));
        }

        foreach (var button in _knownTags)
        {
            button.IsChecked = _viewModel.Items.Contains((string)button.Tag!);
        }
    }

    private Border CreateSelectedTag(string tag)
    {
        var removeButton = new Button { Classes = { "tool" }, Focusable = false, Content = CreateIcon("mac_close", "IconRemoveBrush", 10, 2) };
        ToolTip.SetTip(removeButton, Properties.Resources.Delete);
        AutomationProperties.SetName(removeButton, $"{Properties.Resources.Delete}: {tag}");
        removeButton.Click += (_, _) => _viewModel.RemoveItem.Execute(tag);

        var border = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 2, 2, 2),
            Margin = new Thickness(3),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children = { new TextBlock { Text = tag, FontSize = 16, VerticalAlignment = VerticalAlignment.Center }, removeButton }
            }
        };

        border.Bind(Border.BackgroundProperty, this.GetResourceObservable("ActiveNodeBrush"));
        return border;
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        // Enter adds the typed tag. When the field is empty, Enter closes the dialog
        if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(_input.Text))
        {
            AddTypedTags();
            e.Handled = true;
        }
    }

    private void AddTypedTags()
    {
        _viewModel.NewItem = _input.Text ?? "";
        _viewModel.AddItem.Execute(null);
        _input.Text = "";
        _input.Focus();
    }

    private void Accept()
    {
        // A tag which has been typed but not added must not be lost
        AddTypedTags();
        _isAccepted = true;
        Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _input.Focus();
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
    public static async Task<IEnumerable<string>?> ShowAsync(Window? owner, SelectTagsViewModel viewModel)
    {
        var dialog = new SelectTagsDialog(viewModel);
        await dialog.ShowModalAsync(owner);
        return dialog._isAccepted ? [.. viewModel.Items] : null;
    }
}
