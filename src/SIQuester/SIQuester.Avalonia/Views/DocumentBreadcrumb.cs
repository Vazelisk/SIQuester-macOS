using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Path = Avalonia.Controls.Shapes.Path;

namespace SIQuester.Mac.Views;

/// <summary>
/// One breadcrumb: a title which selects the node and an arrow which lists its children.
/// </summary>
public sealed class DocumentBreadcrumb : DockPanel
{
    private readonly TextBlock _title = new() { TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
    private readonly DocumentToolButton _body = new() { Classes = { "crumb" } };

    private readonly DocumentToolButton _arrow = new()
    {
        Classes = { "crumbMenu" },
        Content = new Path
        {
            Data = Geometry.Parse("M0,0L4,4L0,8Z"),
            [!Shape.FillProperty] = new DynamicResourceExtension("IconBrush")
        }
    };

    private IItemViewModel? _node;

    public DocumentBreadcrumb()
    {
        SetDock(_arrow, Dock.Right);
        _body.Content = _title;
        _title[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("WindowForegroundBrush");

        Children.Add(_arrow);
        Children.Add(_body);

        ToolTip.SetTip(_arrow, Loc.T("Вложенные элементы", "Child items"));
        _body.Click += (_, _) => Navigate(_node);
        DocumentMenus.Attach(_arrow, CreateMenu);
    }

    private static void Navigate(IItemViewModel? node) => PackageItemMover.GetDocument(node)?.Navigate.Execute(node);

    private IEnumerable<Control> CreateMenu()
    {
        if (_node == null)
        {
            return [];
        }

        var activeChain = PackageItemMover.GetDocument(_node)?.ActiveChain ?? [];
        return DocumentNodes.GetChildren(_node).Select(child => DocumentMenus.Option(DocumentNodes.GetTitle(child), activeChain.Contains(child), () => Navigate(child)));
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        SetNode(DataContext as IItemViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SetNode(DataContext as IItemViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        SetNode(null);
    }

    private void SetNode(IItemViewModel? node)
    {
        if (_node == node)
        {
            return;
        }

        if (_node != null)
        {
            _node.GetModel().PropertyChanged -= Model_PropertyChanged;
            GetChildrenNotifier(_node)?.CollectionChanged -= Children_CollectionChanged;
        }

        _node = node;

        if (_node != null)
        {
            _node.GetModel().PropertyChanged += Model_PropertyChanged;
            GetChildrenNotifier(_node)?.CollectionChanged += Children_CollectionChanged;
            Update();
        }
    }

    private static INotifyCollectionChanged? GetChildrenNotifier(IItemViewModel node) => DocumentNodes.GetChildren(node) as INotifyCollectionChanged;

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void Children_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();

    private void Update()
    {
        if (_node != null)
        {
            _title.Text = DocumentNodes.GetTitle(_node);
            _arrow.IsVisible = DocumentNodes.GetChildren(_node).Count > 0;
        }
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var result = base.ArrangeOverride(arrangeSize);

        // The tooltip is needed only when the title is cut
        var isCut = _title.TextLayout.TextLines.Any(line => line.HasCollapsed);
        ToolTip.SetTip(_body, isCut ? _title.Text : null);
        return result;
    }
}
