using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Shows authors, sources and comments of a node. The editor is created only when the node has them: most nodes do not.
/// </summary>
public sealed class InfoHost : Decorator
{
    private readonly NodeWatcher<IItemViewModel> _node;

    public InfoHost()
    {
        _node = new NodeWatcher<IItemViewModel>(this, Attach, Detach);

        // The view which has waited for the user is hidden if he leaves the field empty
        AddHandler(LostFocusEvent, (_, _) => Dispatcher.UIThread.Post(Update), RoutingStrategies.Bubble, true);
    }

    private void Attach(IItemViewModel node)
    {
        node.Info.Authors.CollectionChanged += Info_CollectionChanged;
        node.Info.Sources.CollectionChanged += Info_CollectionChanged;
        node.Info.Comments.PropertyChanged += Info_PropertyChanged;
        node.Info.ShowmanComments.PropertyChanged += Info_PropertyChanged;
        IsVisible = false; // It was visible because of the previous node
        Update();
    }

    private void Detach(IItemViewModel node)
    {
        node.Info.Authors.CollectionChanged -= Info_CollectionChanged;
        node.Info.Sources.CollectionChanged -= Info_CollectionChanged;
        node.Info.Comments.PropertyChanged -= Info_PropertyChanged;
        node.Info.ShowmanComments.PropertyChanged -= Info_PropertyChanged;
    }

    private void Info_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();

    private void Info_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        var hasInfo = _node.Value != null && HasInfo(_node.Value.Info);

        if (hasInfo && Child == null)
        {
            Child = new InfoView();
        }

        IsVisible = hasInfo || (IsVisible && InfoView.IsEdited(Child));
    }

    /// <summary>
    /// Is there anything to show.
    /// </summary>
    internal static bool HasInfo(InfoViewModel info) =>
        info.Authors.Count > 0 || info.Sources.Count > 0 || info.Comments.Text.Length > 0 || info.ShowmanComments.HasValue;
}
