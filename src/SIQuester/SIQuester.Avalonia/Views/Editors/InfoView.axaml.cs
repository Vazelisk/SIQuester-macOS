using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits common information of a package, a round, a theme or a question: authors, sources, comments, comments for the showman.
/// </summary>
public sealed partial class InfoView : UserControl
{
    public static readonly StyledProperty<bool> ShowEmptyProperty =
        AvaloniaProperty.Register<InfoView, bool>(nameof(ShowEmpty));

    private IItemViewModel? _node;
    private LinksRow? _authors;
    private LinksRow? _sources;
    private CommentRow? _comments;
    private CommentRow? _showmanComments;
    private bool _isShown;
    private bool _isUpdateScheduled;

    /// <summary>
    /// Shows rows which have no values as empty fields.
    /// </summary>
    public bool ShowEmpty
    {
        get => GetValue(ShowEmptyProperty);
        set => SetValue(ShowEmptyProperty, value);
    }

    /// <summary>
    /// Shown rows.
    /// </summary>
    internal IEnumerable<InfoRow> Rows => root.Children.OfType<InfoRow>();

    public InfoView()
    {
        InitializeComponent();

        // An emptied comment disappears when its field loses the focus
        AddHandler(LostFocusEvent, (_, _) => ScheduleUpdate(), RoutingStrategies.Bubble, true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        var node = DataContext as IItemViewModel;

        if (node == _node)
        {
            return;
        }

        Unsubscribe();
        Clear();
        _node = node;

        if (_isShown)
        {
            Subscribe();
            Update();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ShowEmptyProperty)
        {
            Clear();
            Update();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isShown = true;
        Subscribe();
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isShown = false;
        Unsubscribe();
        base.OnDetachedFromVisualTree(e);
    }

    private void Subscribe()
    {
        if (_node is { Info: var info })
        {
            info.Authors.CollectionChanged += Links_CollectionChanged;
            info.Sources.CollectionChanged += Links_CollectionChanged;
            info.Comments.PropertyChanged += Comments_PropertyChanged;
            info.ShowmanComments.PropertyChanged += Comments_PropertyChanged;
        }
    }

    private void Unsubscribe()
    {
        if (_node is { Info: var info })
        {
            info.Authors.CollectionChanged -= Links_CollectionChanged;
            info.Sources.CollectionChanged -= Links_CollectionChanged;
            info.Comments.PropertyChanged -= Comments_PropertyChanged;
            info.ShowmanComments.PropertyChanged -= Comments_PropertyChanged;
        }
    }

    private void Links_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleUpdate();

    private void Comments_PropertyChanged(object? sender, PropertyChangedEventArgs e) => ScheduleUpdate();

    private void ScheduleUpdate()
    {
        if (_isUpdateScheduled)
        {
            return;
        }

        _isUpdateScheduled = true;

        Dispatcher.UIThread.Post(() =>
        {
            _isUpdateScheduled = false;
            Update();
        });
    }

    private void Clear()
    {
        // The text being typed belongs to the previous node
        foreach (var row in Rows.ToArray())
        {
            row.Commit();
        }

        root.Children.Clear();
        (_authors, _sources, _comments, _showmanComments) = (null, null, null, null);
    }

    private void Update()
    {
        if (_node is not { Info: var info } || !_isShown)
        {
            return;
        }

        var rows = new List<Control>(4);

        if (ShowEmpty || info.Authors.Count > 0)
        {
            _authors ??= new LinksRow(Strings.AuthorsHeader, info.Authors, ShowEmpty);
            _authors.Update();
            rows.Add(_authors);
        }

        if (ShowEmpty || info.Sources.Count > 0)
        {
            _sources ??= new LinksRow(Strings.SourcesHeader, info.Sources, ShowEmpty);
            _sources.Update();
            rows.Add(_sources);
        }

        // A field being edited stays on its place even if its text has been deleted
        if (ShowEmpty || info.Comments.Text.Length > 0 || IsEdited(_comments))
        {
            _comments ??= new CommentRow(Strings.CommentsHeader, info.Comments, () => info.Comments.Text, text => info.Comments.Text = text, ShowEmpty);
            rows.Add(_comments);
        }

        // Only questions have such comments in the editor, but a package can contain them anywhere
        if (info.ShowmanComments.HasValue || (ShowEmpty && _node is QuestionViewModel) || IsEdited(_showmanComments))
        {
            _showmanComments ??= new CommentRow(
                Strings.ShowmanCommentsHeader,
                info.ShowmanComments,
                () => info.ShowmanComments.Text,
                text => info.ShowmanComments.Text = text,
                ShowEmpty);

            rows.Add(_showmanComments);
        }

        EditorUi.SetChildren(root, rows);

        foreach (var row in Rows)
        {
            row.ActivateIfRequested();
        }
    }

    /// <summary>
    /// The focus also leaves the field when the user switches to another application, for example to copy a text for a new comment.
    /// The empty field must wait for him.
    /// </summary>
    internal static bool IsEdited(Control? control) =>
        control is { Parent: not null } && (control.IsKeyboardFocusWithin || TopLevel.GetTopLevel(control) is Window { IsActive: false });
}
