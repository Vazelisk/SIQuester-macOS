using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;
using ModelResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Cell of the tiles view. Its look is defined by styles: the name of the cell kind and the name of the row kind with the prefix "in" are style classes.
/// </summary>
/// <remarks>
/// Cells read the model in <see cref="Refresh" />. The view calls it after every change of the document,
/// so cells do not subscribe to numerous models and always show actual data, also after undo.
/// </remarks>
internal abstract class FlatCellView : Border
{
    private readonly List<INotifyPropertyChanged> _watchedNodes = [];

    protected FlatCellView(FlatCell cell)
    {
        Cell = cell;
        Classes.Add("flatCell");
        Classes.Add(cell.Kind.ToString());
    }

    /// <summary>
    /// Creates a view for the cell.
    /// </summary>
    public static FlatCellView Create(FlatCell cell, FlatRowKind rowKind)
    {
        FlatCellView view = cell.Kind switch
        {
            FlatCellKind.QuestionTile => new QuestionTileView(cell),
            FlatCellKind.QuestionCard => new QuestionCardView(cell),
            FlatCellKind.Add => new AddCellView(cell),
            FlatCellKind.RoundPanel => new RoundPanelView(cell),
            _ => new TitleCellView(cell),
        };

        view.Classes.Add("in" + rowKind);
        return view;
    }

    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>
    /// Cell position and node.
    /// </summary>
    public FlatCell Cell { get; set; }

    public IItemViewModel Node => Cell.Node;

    /// <summary>
    /// Text which is replaced with a field during editing in place.
    /// </summary>
    public abstract TextBlock? EditedText { get; }

    /// <summary>
    /// Part of the cell which is covered by the field.
    /// </summary>
    public virtual Control EditedPart => this;

    /// <summary>
    /// Shows actual model data.
    /// </summary>
    public virtual void Refresh(FlatViewContext context)
    {
        Classes.Set("selected", Cell.IsNode && context.ActiveNode == Node);

        // Questions are not shown at the smallest scale, so the theme shows where the selected one is
        Classes.Set("inside", Cell.Kind == FlatCellKind.ThemeTile && (context.ActiveNode as QuestionViewModel)?.OwnerTheme == Node);
        UpdateDragged();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        for (IItemViewModel? node = Node; node != null; node = node.Owner)
        {
            if (node is INotifyPropertyChanged notifier)
            {
                notifier.PropertyChanged += Node_PropertyChanged;
                _watchedNodes.Add(notifier);
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        // Owners could have been changed, so exactly those objects are released which have been watched
        foreach (var node in _watchedNodes)
        {
            node.PropertyChanged -= Node_PropertyChanged;
        }

        _watchedNodes.Clear();
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IItemViewModel.IsDragged))
        {
            UpdateDragged();
        }
    }

    /// <summary>
    /// A dragged theme or round fades together with everything inside it.
    /// </summary>
    private void UpdateDragged()
    {
        var isDragged = false;

        for (IItemViewModel? node = Node; node != null && !isDragged; node = node.Owner)
        {
            isDragged = node.IsDragged;
        }

        Classes.Set("dragged", isDragged);
    }

    /// <summary>
    /// Creates the tooltip content only when the tooltip is opened: it is always actual and costs nothing for tiles which are not looked at.
    /// </summary>
    /// <param name="create">Creates the content. Null means that there is nothing to show.</param>
    /// <param name="isOptional">Tooltips of tiles can be switched off in the settings, full names of titles are always available.</param>
    protected void SetToolTip(Func<object?> create, bool isOptional)
    {
        ToolTip.SetTip(this, "");

        ToolTip.AddToolTipOpeningHandler(this, (_, e) =>
        {
            if (e.Source != this)
            {
                return; // Tooltip of a mark
            }

            var tip = isOptional && !AppSettings.Default.ShowToolTips ? null : create();
            ToolTip.SetTip(this, tip ?? "");
            e.Cancel = tip == null;
        });
    }
}

/// <summary>
/// Name of a package, a round or a theme.
/// </summary>
internal sealed class TitleCellView : FlatCellView
{
    private readonly TextBlock _title = new() { Classes = { "title" } };
    private readonly TextBlock? _count;
    private readonly Ellipse? _mark;
    private FlatViewContext? _context;

    public TitleCellView(FlatCell cell) : base(cell)
    {
        if (cell.Kind == FlatCellKind.ThemeTile)
        {
            _count = new TextBlock { Classes = { "count" } };
            _mark = new Ellipse { Classes = { "mark", "noAnswer" }, HorizontalAlignment = HorizontalAlignment.Left };
            Child = new Panel { Children = { _title, _count, _mark } };
        }
        else
        {
            Child = _title;
        }

        SetToolTip(CreateToolTip, cell.Kind == FlatCellKind.ThemeTile);
    }

    public override TextBlock EditedText => _title;

    public override void Refresh(FlatViewContext context)
    {
        base.Refresh(context);
        _context = context;

        var name = Node.GetModel().Name;
        var hasName = !string.IsNullOrWhiteSpace(name);

        _title.Text = hasName ? name : SIQuester.Properties.Resources.Empty;
        Classes.Set("unnamed", !hasName);
        AutomationProperties.SetName(this, _title.Text);

        if (Node is RoundViewModel round)
        {
            Classes.Set("final", round.Model.Type == RoundTypes.Final);
        }

        if (Node is ThemeViewModel theme && _count != null && _mark != null)
        {
            _count.Text = theme.Questions.Count.ToString();
            var issues = QuestionIssueFinder.Describe(theme, context.Files);
            _mark.IsVisible = issues != null;
            ToolTip.SetTip(_mark, issues);
        }
    }

    private string? CreateToolTip()
    {
        var name = Node.GetModel().Name;

        if (string.IsNullOrWhiteSpace(name) || _context == null)
        {
            return null;
        }

        return Node is ThemeViewModel theme && QuestionIssueFinder.Describe(theme, _context.Files) is { } issues
            ? $"{name}{Environment.NewLine}{issues}"
            : name;
    }
}

/// <summary>
/// Question price with marks of unfinished parts.
/// </summary>
internal sealed class QuestionTileView : FlatCellView
{
    private readonly TextBlock _price = new() { Classes = { "price" } };
    private readonly StackPanel _marks = new() { Classes = { "marks" }, IsVisible = false };
    private QuestionIssues? _issues;
    private FlatViewContext? _context;

    public QuestionTileView(FlatCell cell) : base(cell)
    {
        Child = new Panel { Children = { _price, _marks } };
        SetToolTip(() => _context == null ? null : QuestionCardContent.CreateToolTip((QuestionViewModel)Node, _context.Files), true);
    }

    public override TextBlock EditedText => _price;

    public override void Refresh(FlatViewContext context)
    {
        base.Refresh(context);
        _context = context;

        var question = ((QuestionViewModel)Node).Model;

        // An empty question is a blank tile as in the original editor
        _price.Text = question.Price == Question.InvalidPrice ? "" : DocumentNodes.GetTitle(Node);
        QuestionCardContent.SetTypeClass(Classes, question.TypeName);
        AutomationProperties.SetName(this, NodeCommands.GetTitle(Node));

        UpdateMarks(question, context.Files);
    }

    private void UpdateMarks(Question question, PackageFiles files)
    {
        var issues = QuestionIssueFinder.Find(question, files);

        if (issues != _issues)
        {
            _issues = issues;
            _marks.Children.Clear();
            _marks.IsVisible = issues != QuestionIssues.None;

            AddMark(QuestionIssues.NoContent, "noContent", QuestionIssueFinder.NoContentText);
            AddMark(QuestionIssues.NoAnswer, "noAnswer", QuestionIssueFinder.NoAnswerText);
            AddMark(QuestionIssues.MissingFile, "missingFile", "");
        }

        if (issues.HasFlag(QuestionIssues.MissingFile))
        {
            ToolTip.SetTip(_marks.Children[^1], QuestionIssueFinder.DescribeMissingFiles(question, files));
        }

        void AddMark(QuestionIssues issue, string name, string text)
        {
            if (issues.HasFlag(issue))
            {
                var mark = new Ellipse { Classes = { "mark", name } };
                ToolTip.SetTip(mark, text);
                _marks.Children.Add(mark);
            }
        }
    }
}

/// <summary>
/// Question with its content.
/// </summary>
internal sealed class QuestionCardView : FlatCellView
{
    /// <summary>
    /// Space between the card edge and its content, including the selection frame.
    /// </summary>
    private const double Inset = 8;

    private (string Content, double Width)? _shown;

    public QuestionCardView(FlatCell cell) : base(cell)
    {
    }

    public override TextBlock? EditedText => this.FindDescendant<TextBlock>(text => text.Classes.Contains("price"));

    public override Control EditedPart => EditedText ?? (Control)this;

    public override void Refresh(FlatViewContext context)
    {
        base.Refresh(context);

        var question = (QuestionViewModel)Node;
        var actual = (QuestionCardContent.GetSignature(question, context.Files), Cell.Width);

        if (actual == _shown)
        {
            return;
        }

        _shown = actual;
        QuestionCardContent.SetTypeClass(Classes, question.Model.TypeName);
        AutomationProperties.SetName(this, NodeCommands.GetTitle(question));
        Child = QuestionCardContent.Create(question, context.Files, Cell.Width - 2 * Inset);
    }
}

/// <summary>
/// Button which adds a child to the node.
/// </summary>
internal sealed class AddCellView : FlatCellView
{
    public AddCellView(FlatCell cell) : base(cell)
    {
        var button = new Button
        {
            Classes = { "tool", "add" },
            Focusable = false,
            // The press finishes editing of a name, after that the title can become longer and the button moves: a usual click would miss it
            ClickMode = ClickMode.Press,
            Content = new Icon { Classes = { "add" } },
        };

        ToolTip.SetTip(button, cell.Node switch
        {
            PackageViewModel => ModelResources.AddRound,
            RoundViewModel => ModelResources.AddTheme,
            _ => ModelResources.AddQuestion
        });

        button.Click += (_, _) =>
        {
            Node.IsExpanded = true; // Otherwise the document selects the new item with a delay
            EditCommands.Execute(Node.Add);
        };

        Child = button;
    }

    public override TextBlock? EditedText => null;
}

/// <summary>
/// Part of a round card background.
/// </summary>
internal sealed class RoundPanelView : FlatCellView
{
    private const double Radius = 6;

    public RoundPanelView(FlatCell cell) : base(cell)
    {
    }

    public override TextBlock? EditedText => null;

    public override void Refresh(FlatViewContext context)
    {
        base.Refresh(context);

        var top = Cell.Part.HasFlag(FlatPanelPart.Top) ? Radius : 0;
        var bottom = Cell.Part.HasFlag(FlatPanelPart.Bottom) ? Radius : 0;
        CornerRadius = new CornerRadius(top, top, bottom, bottom);
    }
}
