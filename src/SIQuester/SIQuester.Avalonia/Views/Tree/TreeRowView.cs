using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Row of the package tree: guide lines, expander, "add" button or drag handle, and the editor of the node.
/// </summary>
internal sealed class TreeRowView : Decorator, ICustomHitTest
{
    /// <summary>
    /// Shift of every nesting level.
    /// </summary>
    public const double IndentSize = 20;

    /// <summary>
    /// Free space at the right: the scroll bar is drawn over the content.
    /// </summary>
    public const double RightMargin = 18;

    private const double LeftMargin = 4;
    private const double CornerRadius = 4;

    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<TreeRowView>();

    public static readonly StyledProperty<IBrush?> GuideBrushProperty = AvaloniaProperty.Register<TreeRowView, IBrush?>(nameof(GuideBrush));

    public static readonly StyledProperty<IBrush?> OutlineBrushProperty = AvaloniaProperty.Register<TreeRowView, IBrush?>(nameof(OutlineBrush));

    private readonly Type _nodeType;
    private readonly RowLayout _layout;
    private readonly TreeExpander _expander = new();
    private readonly Control _editor;
    private Button? _addButton;
    private TreeRow? _row;

    static TreeRowView()
    {
        AffectsRender<TreeRowView>(BackgroundProperty, GuideBrushProperty, OutlineBrushProperty, IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<TreeRowView>(true);
        IsTabStopProperty.OverrideDefaultValue<TreeRowView>(false);
    }

    /// <summary>
    /// Creates a control which can show nodes of the same type.
    /// </summary>
    public TreeRowView(IItemViewModel node)
    {
        _nodeType = node.GetType();

        _editor = node switch
        {
            PackageViewModel => new PackageEditor(),
            RoundViewModel => new RoundEditor(),
            ThemeViewModel => new ThemeEditor(),
            QuestionViewModel => new QuestionEditor(),
            _ => throw new ArgumentException($"Unknown node type: {_nodeType}", nameof(node))
        };

        FocusAdorner = null; // The row draws its own outline
        _expander.Toggled += OnToggled;
        GettingFocus += OnGettingFocus;
        Child = _layout = new RowLayout(_expander, _editor, node is QuestionViewModel ? new TreeGrip() : null);

        // Screen readers skip simple panels
        AutomationProperties.SetIsControlElementOverride(this, true);
        AutomationProperties.SetControlTypeOverride(this, AutomationControlType.TreeItem);
    }

    /// <summary>
    /// Shown row. Null for controls which wait for reusing.
    /// </summary>
    public TreeRow? Row
    {
        get => _row;
        set
        {
            if (_row == value)
            {
                return;
            }

            if (_row != null)
            {
                ((INotifyPropertyChanged)_row.Node).PropertyChanged -= Node_PropertyChanged;
            }

            _row = value;

            if (_row == null)
            {
                ((ITreeRowEditor)_editor).Release();
                return;
            }

            ((INotifyPropertyChanged)_row.Node).PropertyChanged += Node_PropertyChanged;

            DataContext = _row.Node;
            EditScope.SetNode(this, _row.Node);
            _layout.Indent = GetIndent(_row.Level);
            UpdateExpander();
            UpdateDragged();
            Refresh(); // The control can get the same node again after its parts have been released, then the data context is not changed
        }
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>
    /// Brush of vertical lines which connect nested nodes with their owners.
    /// </summary>
    public IBrush? GuideBrush
    {
        get => GetValue(GuideBrushProperty);
        set => SetValue(GuideBrushProperty, value);
    }

    /// <summary>
    /// Brush of the outline around the focused row and around the row which accepts a dragged file.
    /// </summary>
    public IBrush? OutlineBrush
    {
        get => GetValue(OutlineBrushProperty);
        set => SetValue(OutlineBrushProperty, value);
    }

    /// <summary>
    /// Is the node active in the document.
    /// </summary>
    public bool IsActive
    {
        get => Classes.Contains("active");
        set
        {
            Classes.Set("active", value);
            IsTabStop = value; // The Tab key goes through editors and enters only the active row itself
            UpdateAddButton();
        }
    }

    /// <summary>
    /// Can a dragged file be dropped here.
    /// </summary>
    public bool IsDropTarget
    {
        get => Classes.Contains("dropTarget");
        set
        {
            Classes.Set("dropTarget", value);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets the left edge of rows with the given nesting level.
    /// </summary>
    public static double GetIndent(int level) => LeftMargin + level * IndentSize;

    /// <summary>
    /// Can the control be reused for the node.
    /// </summary>
    public bool CanShow(IItemViewModel node) => node.GetType() == _nodeType;

    /// <inheritdoc cref="ITreeRowEditor.StartEditing" />
    public void StartEditing(Visual? source = null) => ((ITreeRowEditor)_editor).StartEditing(source);

    /// <inheritdoc cref="ITreeRowEditor.Refresh" />
    public void Refresh()
    {
        ((ITreeRowEditor)_editor).Refresh();
        UpdateName();
    }

    /// <summary>
    /// Shows whether the row can be expanded and is it expanded now.
    /// </summary>
    public void UpdateExpander()
    {
        _expander.IsVisible = _row?.IsExpandable == true;
        _expander.IsExpanded = _row?.Node.IsExpanded == true;
        InvalidateVisual();
    }

    /// <summary>
    /// The whole row reacts to the pointer, including empty areas.
    /// </summary>
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    /// <summary>
    /// Buttons inside the row do not take the focus, so a click on them would move it from the edited field to the row itself.
    /// </summary>
    private void OnGettingFocus(object? sender, FocusChangingEventArgs e)
    {
        if (e.NavigationMethod == NavigationMethod.Pointer
            && e.NewFocusedElement == this
            && e.OldFocusedElement is Visual field
            && this.IsVisualAncestorOf(field)
            && this.FindDescendant<Button>(button => button.IsPointerOver) != null)
        {
            e.TryCancel();
        }
    }

    private void OnToggled(bool includeNested)
    {
        if (_row?.Node is { } node)
        {
            NodeCommands.SetExpanded(node, !node.IsExpanded, includeNested);
        }
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IItemViewModel.IsDragged))
        {
            UpdateDragged();
        }
    }

    private void UpdateDragged() => _editor.Opacity = _row?.Node.IsDragged == true ? 0.3 : 1;

    /// <summary>
    /// Sets the text for screen readers.
    /// </summary>
    private void UpdateName() => AutomationProperties.SetName(this, _row == null ? "" : NodeCommands.GetTitle(_row.Node));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsPointerOverProperty)
        {
            UpdateAddButton();
        }
    }

    /// <summary>
    /// Shows the "add" button under the pointer and in the active row. The button is created when it is needed for the first time.
    /// </summary>
    private void UpdateAddButton()
    {
        var isVisible = (IsPointerOver || IsActive) && _row?.Node is not (null or QuestionViewModel);

        if (_addButton == null)
        {
            if (!isVisible)
            {
                return;
            }

            _addButton = new Button
            {
                Classes = { "tool" },
                Focusable = false,
                Padding = new Thickness(3),
                Content = new Icon { Classes = { "treeAdd" }, Data = this.FindResource("app_add") as Geometry, IconSize = 12 },
            };

            ToolTip.SetTip(_addButton, NodeCommands.GetAddHeader(_row!.Node));
            _addButton.Click += (_, _) => EditCommands.Execute(_row?.Node.Add);
            _layout.Tool = _addButton;
        }

        _addButton.IsVisible = isVisible;
    }

    public override void Render(DrawingContext context)
    {
        if (_row == null)
        {
            return;
        }

        var left = _layout.Indent;
        var area = new Rect(left, 0, Math.Max(0, Bounds.Width - left - RightMargin / 2), Bounds.Height);

        if (Background != null)
        {
            context.DrawRectangle(Background, null, area, CornerRadius, CornerRadius);
        }

        if (GuideBrush != null)
        {
            var pen = new Pen(GuideBrush);

            for (var level = 0; level < _row.Level; level++)
            {
                DrawGuide(context, pen, level, 0);
            }

            if (_row is { HasChildren: true, Node.IsExpanded: true })
            {
                DrawGuide(context, pen, _row.Level, _expander.Bounds.Bottom);
            }
        }

        if (OutlineBrush != null && (IsFocused || IsDropTarget))
        {
            context.DrawRectangle(null, new Pen(OutlineBrush, 1.5), area.Deflate(0.75), CornerRadius, CornerRadius);
        }
    }

    private void DrawGuide(DrawingContext context, Pen pen, int level, double top)
    {
        var x = Math.Round(GetIndent(level) + TreeExpander.Size / 2) + 0.5;
        context.DrawLine(pen, new Point(x, top), new Point(x, Bounds.Height));
    }

    /// <summary>
    /// Places the expander and the tool to the left of the editor, at the height of its first line.
    /// </summary>
    private sealed class RowLayout : Panel
    {
        private const double VerticalMargin = 1;

        /// <summary>
        /// Height of a field with a single line of text relative to its font size.
        /// </summary>
        private const double LineHeight = 1.4;

        private readonly TreeExpander _expander;
        private readonly Control _editor;
        private Control? _tool;
        private double _indent;

        public RowLayout(TreeExpander expander, Control editor, Control? tool)
        {
            _expander = expander;
            _editor = editor;

            Children.Add(expander);
            Tool = tool;
            Children.Add(editor);
        }

        /// <summary>
        /// Distance from the left edge to the expander.
        /// </summary>
        public double Indent
        {
            get => _indent;
            set
            {
                if (_indent != value)
                {
                    _indent = value;
                    InvalidateMeasure();
                }
            }
        }

        /// <summary>
        /// Control between the expander and the editor.
        /// </summary>
        public Control? Tool
        {
            get => _tool;
            set
            {
                _tool = value;

                if (_tool != null)
                {
                    Children.Insert(1, _tool);
                }
            }
        }

        private double EditorLeft => _indent + 2 * TreeExpander.Size;

        protected override Size MeasureOverride(Size availableSize)
        {
            var toolSize = new Size(TreeExpander.Size, TreeExpander.Size);
            _expander.Measure(toolSize);
            _tool?.Measure(toolSize);
            _editor.Measure(new Size(Math.Max(0, availableSize.Width - EditorLeft - RightMargin), double.PositiveInfinity));

            return new Size(availableSize.Width, Math.Max(TreeExpander.Size, _editor.DesiredSize.Height) + 2 * VerticalMargin);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _editor.Arrange(new Rect(EditorLeft, VerticalMargin, Math.Max(0, finalSize.Width - EditorLeft - RightMargin), finalSize.Height - 2 * VerticalMargin));

            // A long name takes several lines
            var title = ((ITreeRowEditor)_editor).TitleElement;
            var lineHeight = title is TextBox box ? Math.Min(box.Bounds.Height, box.FontSize * LineHeight) : title.Bounds.Height;
            var center = title.TranslatePoint(new Point(0, lineHeight / 2), this)?.Y ?? finalSize.Height / 2;
            var top = Math.Max(0, Math.Round(center - TreeExpander.Size / 2));

            _expander.Arrange(new Rect(_indent, top, TreeExpander.Size, TreeExpander.Size));
            _tool?.Arrange(new Rect(_indent + TreeExpander.Size, top, TreeExpander.Size, TreeExpander.Size));
            return finalSize;
        }
    }
}
