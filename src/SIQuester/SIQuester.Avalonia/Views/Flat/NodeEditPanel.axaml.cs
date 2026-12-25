using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using ModelResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Describes a place of a text field in the edit panel. The same field of another node can be found by it.
/// </summary>
/// <param name="Section">Type of the editor which contains the field, or null for own fields of the panel.</param>
/// <param name="Index">Number of the field in this editor.</param>
internal readonly record struct FieldPlace(Type? Section, int Index);

/// <summary>
/// Editors of the selected package, round, theme or question.
/// </summary>
public sealed partial class NodeEditPanel : UserControl
{
    public static readonly StyledProperty<bool> ShowHeaderProperty = AvaloniaProperty.Register<NodeEditPanel, bool>(nameof(ShowHeader), true);

    /// <summary>
    /// Shows the node type and buttons of the node. The floating panel has its own ones.
    /// </summary>
    public bool ShowHeader
    {
        get => GetValue(ShowHeaderProperty);
        set => SetValue(ShowHeaderProperty, value);
    }

    public NodeEditPanel()
    {
        InitializeComponent();
        UpdateMargin();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyDown);
    }

    /// <summary>
    /// Raised when the user has finished editing from the keyboard and the focus must return to tiles.
    /// </summary>
    internal event Action? EditingFinished;

    /// <summary>
    /// Raised when the next (true) or the previous (false) question must be selected.
    /// </summary>
    internal event Action<bool>? QuestionRequested;

    /// <summary>
    /// Node being edited.
    /// </summary>
    internal IItemViewModel? Node => card.Content as IItemViewModel;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ShowHeaderProperty)
        {
            UpdateMargin();
        }
    }

    /// <summary>
    /// The scroll bar is shown over the right margin, so it does not cover buttons.
    /// </summary>
    private void UpdateMargin() => card.Margin = new Thickness(12, ShowHeader ? 10 : 0, 16, 10);

    /// <summary>
    /// Shows editors of the node.
    /// </summary>
    /// <remarks>
    /// Controls are reused for nodes of the same type, so the typed text must be written before the node is changed:
    /// afterwards it would be replaced with the value of the new node.
    /// </remarks>
    internal void SetNode(IItemViewModel? node)
    {
        if (node != Node)
        {
            Commit();

            // The same part of the next question stays visible: answers can be reviewed one after another
            if (node?.GetType() != Node?.GetType())
            {
                scroller.Offset = default;
            }

            EditScope.SetNode(card, node);
            card.Content = node;
        }

        if (node != null && QDocument.ActivatedObject == node)
        {
            Dispatcher.UIThread.Post(FocusActivatedNode, DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Writes the text being typed in the panel.
    /// </summary>
    internal void Commit()
    {
        if (!IsKeyboardFocusWithin || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Control focused)
        {
            return;
        }

        if (focused.FindAncestor<ICommitEditor>() is { } editor)
        {
            editor.Commit();
        }
        else if (focused is TextBox { IsReadOnly: false } box)
        {
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
    }

    #region Fields

    /// <summary>
    /// Place of the text field which has the focus.
    /// </summary>
    internal FieldPlace? FocusedField
    {
        get
        {
            if (this.FindDescendant<TextBox>(item => item.IsFocused) is not { } box)
            {
                return null;
            }

            var section = GetSection(box);
            return new FieldPlace(section, GetFields(section).ToList().IndexOf(box));
        }
    }

    private static Type? GetSection(TextBox box) =>
        box.FindAncestor<UserControl>(control => control is QuestionParametersView or AnswersView or InfoView)?.GetType();

    private IEnumerable<TextBox> GetFields(Type? section) => this
        .GetVisualDescendants()
        .OfType<TextBox>()
        .Where(box => box is { IsReadOnly: false, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && GetSection(box) == section);

    /// <summary>
    /// Moves the focus to the field.
    /// </summary>
    /// <param name="place">Place of the field. By default, and when there is no such field, the main one gets the focus.</param>
    internal void FocusField(FieldPlace? place = null)
    {
        UpdateLayout();

        var fields = place is { } value ? GetFields(value.Section).Take(value.Index + 1) : [];
        var field = fields.LastOrDefault() ?? FindMainField();

        field?.Focus();
        field?.SelectAll();
    }

    /// <summary>
    /// Finds the field which is filled first: a name of a package, a round or a theme, the text of a question.
    /// When a question consists of media only, it is the right answer.
    /// </summary>
    private TextBox? FindMainField() =>
        GetFields(typeof(QuestionParametersView)).FirstOrDefault(box => box.AcceptsReturn) // Content is the only parameter with several lines
        ?? GetFields(typeof(AnswersView)).FirstOrDefault()
        ?? GetFields(null).FirstOrDefault(box => box.Classes.Contains("main"));

    /// <summary>
    /// Moves the focus to the name of a node which has just been created.
    /// </summary>
    private void FocusActivatedNode()
    {
        if (Node == null || QDocument.ActivatedObject != Node)
        {
            return;
        }

        QDocument.ActivatedObject = null;

        // The restriction is the only field of a package which can be activated. The model contains a placeholder at that moment
        if (Node is PackageViewModel package && GetFields(null).FirstOrDefault(item => item.Classes.Contains("restriction")) is { } restriction)
        {
            if (package.Model.Restriction == ModelResources.Restriction)
            {
                restriction.Clear();
            }

            restriction.Focus();
            return;
        }

        FocusField();
    }

    /// <summary>
    /// Returns from a text of a question to tiles at once. In the tree Escape selects the content item which contains the text.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Escape, Source: TextBox box } && box.FindAncestor<ContentItemView>()?.TextBox == box)
        {
            FinishEditing(e);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (e.Source is TextBox field && field.Classes.Contains("fieldBox"))
            {
                // Forget the typed text, as in the tree
                BindingOperations.GetBindingExpressionBase(field, TextBox.TextProperty)?.UpdateTarget();
            }

            FinishEditing(e);
        }
        else if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Source: TextBox { AcceptsReturn: false } })
        {
            FinishEditing(e);
        }
    }

    private void FinishEditing(KeyEventArgs e)
    {
        e.Handled = true;
        Commit();
        EditingFinished?.Invoke();
    }

    #endregion

    #region Buttons

    private void SwitchEmpty_Click(object? sender, RoutedEventArgs e) => EditCommands.Execute((Node as QuestionViewModel)?.SwitchEmpty);

    private void Previous_Click(object? sender, RoutedEventArgs e) => QuestionRequested?.Invoke(false);

    private void Next_Click(object? sender, RoutedEventArgs e) => QuestionRequested?.Invoke(true);

    private void Publisher_GotFocus(object? sender, FocusChangedEventArgs e) => (Node as PackageViewModel)?.Document.StorageContext.EnsureLoaded();

    private void Today_Click(object? sender, RoutedEventArgs e) => EditCommands.Execute((Node as PackageViewModel)?.SetDateToday);

    /// <summary>
    /// Quality control can be refused when the package has errors, so the box shows the value which has been really set.
    /// </summary>
    private void QualityControl_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box || Node is not PackageViewModel package)
        {
            return;
        }

        EditCommands.Flush();

        try
        {
            package.HasQualityControl = box.IsChecked == true;
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }

        box.SetCurrentValue(CheckBox.IsCheckedProperty, package.HasQualityControl);
    }

    #endregion
}
