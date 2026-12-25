using Avalonia.Input;
using SIPackages.Core;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Keyboard commands of a content list.
/// </summary>
internal sealed class ContentKeyboard(ContentItemsView view)
{
    /// <summary>
    /// Processes a key pressed while an item is focused. Text fields process keys themselves.
    /// </summary>
    /// <returns>Has the key been processed.</returns>
    public bool OnItemKeyDown(ContentItemView itemView, KeyEventArgs e)
    {
        if (view.Items is not { } items)
        {
            return false;
        }

        var isCommand = e.KeyModifiers.IsCommand();
        var isShift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        var isAlt = (e.KeyModifiers & KeyModifiers.Alt) != 0;

        switch (e.Key)
        {
            case Key.Left or Key.Right when isAlt:
                EditorUi.Execute(() => ContentOperations.Shift(items, view.Selection.Items, e.Key == Key.Right));
                return true;

            case Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End when !isCommand && !isAlt:
                return MoveFocus(itemView, e.Key, isShift);

            case Key.Delete or Key.Back:
                EditorUi.Execute(view.DeleteSelection);
                return true;

            case Key.Enter or Key.F2 when !isCommand:
                if (itemView.Item.Model.Type == ContentTypes.Text)
                {
                    itemView.FocusEditor();
                }
                else
                {
                    itemView.EditDuration();
                }

                return true;

            case Key.Space:
                view.Preview(itemView.Item);
                return true;

            case Key.Escape when view.Selection.Count > 1:
                view.Selection.Select(itemView.Item);
                return true;

            case Key.A when isCommand:
                view.Selection.Select([.. items], itemView.Item);
                return true;

            case Key.C when isCommand:
                EditorUi.Execute(view.CopySelection);
                return true;

            case Key.X when isCommand:
                EditorUi.Execute(view.CutSelection);
                return true;

            case Key.D when isCommand:
                EditorUi.Execute(view.DuplicateSelection);
                return true;

            case >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9 when e.KeyModifiers == KeyModifiers.None:
                // A duration can be typed without opening its field
                itemView.EditDuration(((int)(e.Key - (e.Key < Key.NumPad0 ? Key.D0 : Key.NumPad0))).ToString());
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Moves the focus to a neighbour item.
    /// </summary>
    private bool MoveFocus(ContentItemView itemView, Key key, bool extendSelection)
    {
        var views = view.ItemViews.ToList();
        var index = views.IndexOf(itemView);

        var target = key switch
        {
            Key.Left => views.ElementAtOrDefault(index - 1),
            Key.Right => views.ElementAtOrDefault(index + 1),
            Key.Home => views[0],
            Key.End => views[^1],
            _ => FindInNextRow(itemView, key == Key.Down)
        };

        if (target == null)
        {
            // Up and Down move the focus out of the list
            return key is Key.Left or Key.Right;
        }

        if (extendSelection)
        {
            view.Selection.SelectRange(target.Item);
        }
        else
        {
            view.Selection.Select(target.Item);
        }

        target.Focus();
        return true;
    }

    private ContentItemView? FindInNextRow(ContentItemView itemView, bool forward) => view.ItemViews
        .Where(item => forward ? item.Bounds.Top >= itemView.Bounds.Bottom : item.Bounds.Bottom <= itemView.Bounds.Top)
        .OrderBy(item => Math.Abs(item.Bounds.Top - itemView.Bounds.Top))
        .ThenBy(item => Math.Abs(item.Bounds.Center.X - itemView.Bounds.Center.X))
        .FirstOrDefault();

    /// <summary>
    /// Processes a key of a text field before the field itself.
    /// </summary>
    /// <returns>Has the key been processed.</returns>
    public bool OnTextKeyDown(ContentItemView itemView, KeyEventArgs e)
    {
        if (view.Items is not { } items || itemView.TextBox is not { } box)
        {
            return false;
        }

        switch (e.Key)
        {
            case Key.Escape:
                itemView.Commit();
                itemView.Focus();
                return true;

            case Key.Enter when e.KeyModifiers == KeyModifiers.None && !items.IsTopLevel:
                itemView.Commit();
                view.OnEnterPressed();
                return true;

            case Key.Back when string.IsNullOrEmpty(box.Text) && items.Count > 1:
                EditorUi.Execute(() => view.RemoveItem(itemView.Item));
                return true;

            case Key.Back when string.IsNullOrEmpty(box.Text) && !items.IsTopLevel:
                EditorUi.Execute(view.OnEmptyOptionRemoved);
                return true;

            default:
                return false;
        }
    }
}
