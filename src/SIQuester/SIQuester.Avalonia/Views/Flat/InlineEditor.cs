using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Views.Spelling;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Defines how editing in place has been finished.
/// </summary>
internal enum InlineEditResult
{
    /// <summary>
    /// The focus has moved to another control.
    /// </summary>
    FocusLost,

    /// <summary>
    /// Enter or Escape: the focus returns to tiles.
    /// </summary>
    Finished,

    /// <summary>
    /// Tab: the next item must be edited.
    /// </summary>
    Next,

    /// <summary>
    /// Shift+Tab: the previous item must be edited.
    /// </summary>
    Previous,

    /// <summary>
    /// The upper item must be selected.
    /// </summary>
    Up,

    /// <summary>
    /// The lower item must be selected.
    /// </summary>
    Down,
}

/// <summary>
/// Text field placed over a tile: a name of a package, a round or a theme, or a question price.
/// </summary>
/// <remarks>
/// The value is written once when editing is finished, so it is a single undo step. Escape cancels typing.
/// </remarks>
internal sealed class InlineEditor(Canvas layer)
{
    private const double MinimumNameWidth = 160;
    private const double MinimumPriceWidth = 56;

    /// <summary>
    /// Space between the edge of the field and its text.
    /// </summary>
    private const double HorizontalPadding = 5;

    private TextBox? _box;

    /// <summary>
    /// Raised when the field has been closed.
    /// </summary>
    public event Action<InlineEditResult>? Closed;

    /// <summary>
    /// Node being edited or null when the field is closed.
    /// </summary>
    public IItemViewModel? Node { get; private set; }

    /// <summary>
    /// Can the node be edited in place. An empty question has no price.
    /// </summary>
    public static bool CanEdit(IItemViewModel node) => node is not QuestionViewModel question || question.Model.Price != Question.InvalidPrice;

    /// <summary>
    /// Opens the field over the text of the cell.
    /// </summary>
    public void Open(FlatCellView cell, Rect area)
    {
        Close(InlineEditResult.FocusLost);

        Node = cell.Node;
        _box = CreateBox(cell);

        layer.Children.Add(_box);
        Place(area);

        _box.UpdateLayout();
        _box.Focus();
        _box.SelectAll();
    }

    /// <summary>
    /// Moves the field after scrolling. Null means that the cell is not visible any more.
    /// </summary>
    public void Place(Rect? area)
    {
        if (_box == null)
        {
            return;
        }

        if (area is not { } rect)
        {
            Close(InlineEditResult.Finished);
            return;
        }

        var minimumWidth = _box is NumberBox ? MinimumPriceWidth : MinimumNameWidth;
        var width = Math.Max(minimumWidth, rect.Width);
        var height = Math.Max(24, Math.Min(rect.Height, 34));

        _box.Width = width;
        _box.Height = height;

        // The field can be wider than the text: it is centered over a tile and starts together with a text which is aligned to the left
        var shift = _box.TextAlignment == TextAlignment.Center ? (width - rect.Width) / 2 : width > rect.Width ? HorizontalPadding : 0;
        Canvas.SetLeft(_box, Math.Max(0, rect.X - shift));
        Canvas.SetTop(_box, rect.Y + (rect.Height - height) / 2);
    }

    /// <summary>
    /// Writes the typed text and closes the field.
    /// </summary>
    public void Close(InlineEditResult result)
    {
        if (_box is not { } box)
        {
            return;
        }

        _box = null;
        Node = null;

        Commit(box);
        layer.Children.Remove(box);
        Closed?.Invoke(result);
    }

    private static void Commit(TextBox box)
    {
        if (box is ICommitEditor editor)
        {
            editor.Commit();
        }
        else
        {
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
    }

    private TextBox CreateBox(FlatCellView cell)
    {
        TextBox box;

        if (cell.Node is QuestionViewModel question)
        {
            box = new NumberBox { MinWidth = 0 };
            QuestionCardContent.SetTypeClass(box.Classes, question.Model.TypeName);
            box.Bind(NumberBox.ValueProperty, CompiledBinding.Create<Question, int>(model => model.Price, question.Model, mode: BindingMode.TwoWay));
        }
        else
        {
            box = new TextBox { MinWidth = 0 };
            SpellCheck.SetKind(box, SpellingKind.Title);

            box.Bind(TextBox.TextProperty, CompiledBinding.Create<InfoOwner, string>(
                model => model.Name,
                cell.Node.GetModel(),
                FlatConverters.Text,
                BindingMode.TwoWay,
                updateSourceTrigger: UpdateSourceTrigger.LostFocus));
        }

        box.DataContext = cell.Node; // Fields of the document itself, like the search, have their own history of typing
        box.Classes.Add("tileEditor");
        box.VerticalContentAlignment = VerticalAlignment.Center;

        if (cell.EditedText is { } text)
        {
            box.FontSize = Math.Min(text.FontSize, 20);
            box.FontWeight = text.FontWeight;
            box.TextAlignment = text.HorizontalAlignment == HorizontalAlignment.Center ? TextAlignment.Center : TextAlignment.Left;
        }

        box.AddHandler(InputElement.KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, true);

        // Posted: the field must not be removed while the focus is being moved.
        // When the user has opened the menu of the field or switched to another application, the focus will return to the field together with him.
        // Otherwise it would move to the tile, and Backspace would delete the theme or the question instead of a letter
        box.LostFocus += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_box == box && !box.IsKeyboardFocusWithin && box.ContextFlyout?.IsOpen != true && TopLevel.GetTopLevel(box) is not Window { IsActive: false })
            {
                Close(InlineEditResult.FocusLost);
            }
        });

        return box;
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        InlineEditResult? result = (e.Key, e.KeyModifiers) switch
        {
            (Key.Up, KeyModifiers.None) => InlineEditResult.Up,
            (Key.Down, KeyModifiers.None) => InlineEditResult.Down,
            (Key.Tab, KeyModifiers.None) => InlineEditResult.Next,
            (Key.Tab, KeyModifiers.Shift) => InlineEditResult.Previous,
            _ => null
        };

        if (result != null)
        {
            e.Handled = true;
            Close(result.Value);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                // The number field restores its value itself
                BindingOperations.GetBindingExpressionBase((TextBox)sender!, TextBox.TextProperty)?.UpdateTarget();
                break;

            case Key.Enter when e.KeyModifiers == KeyModifiers.None:
                break;

            default:
                return;
        }

        e.Handled = true;
        Close(InlineEditResult.Finished);
    }
}
