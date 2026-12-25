using Avalonia.Controls;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts.Host;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Creates context menus of tree rows. The tiles view uses the same groups of commands.
/// </summary>
internal static class TreeContextMenu
{
    public static MenuFlyout Create(QDocument document, IItemViewModel node) => Create(
        GetAddItems(document, node),
        GetQuestionItems(document, node),
        GetPriceItems(document, node),
        GetClipboardItems(document, node),
        GetMoveItems(node),
        GetExpandItems(node),
        GetRemoveItems(document, node));

    /// <summary>
    /// Creates a menu from groups of commands. Groups are divided by separators, empty ones are skipped.
    /// </summary>
    public static MenuFlyout Create(params IEnumerable<MenuItem>[] groups)
    {
        var menu = new MenuFlyout();

        foreach (var group in groups)
        {
            var items = group.ToArray();

            if (items.Length > 0 && menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

            foreach (var item in items)
            {
                menu.Items.Add(item);
            }
        }

        return menu;
    }

    /// <param name="document">Document which contains the node.</param>
    /// <param name="node">Node.</param>
    /// <param name="isHorizontal">Neighbours of the node are placed to the left and to the right of it. Otherwise they are above and below.</param>
    public static IEnumerable<MenuItem> GetAddItems(QDocument document, IItemViewModel node, bool isHorizontal = false)
    {
        if (NodeCommands.GetAddHeader(node) is { Length: > 0 } header)
        {
            yield return Item(header, () => node.Add.Execute(null), "app_add", "IconAddBrush", PlatformKeys.Command(Key.Enter));
        }

        if (node is ThemeViewModel theme)
        {
            yield return Item(Resources.AddEmptyQuestion, () =>
            {
                theme.AddEmptyQuestion.Execute(null);
                NodeCommands.Show(document, theme.Questions[^1]);
            });
        }

        if (node.Owner is { } owner)
        {
            var (before, after) = isHorizontal
                ? (Loc.T("слева", "on the left"), Loc.T("справа", "on the right"))
                : (Loc.T("выше", "above"), Loc.T("ниже", "below"));

            yield return Item($"{NodeCommands.GetAddHeader(owner)} {before}", () => NodeCommands.InsertSibling(node, false));
            yield return Item($"{NodeCommands.GetAddHeader(owner)} {after}", () => NodeCommands.InsertSibling(node, true));
        }

        if (node is ThemeViewModel or QuestionViewModel)
        {
            yield return Item(Loc.T("Кадры из видео…", "Frames from video…"), () => FrameGrabber.Open(document, node), "mac_film");
        }
    }

    public static IEnumerable<MenuItem> GetQuestionItems(QDocument document, IItemViewModel node)
    {
        if (node is not QuestionViewModel question)
        {
            yield break;
        }

        var isEmpty = question.Model.Price == Question.InvalidPrice;

        if (!isEmpty)
        {
            yield return Item(Resources.PlayQuestion, () => document.PlayQuestion.Execute(question), "app_play", "IconAddBrush", PlatformKeys.Command(Key.P));
            yield return EditorUi.CreateSubmenu(Resources.QuestionType, DocumentMenus.CreateQuestionTypeMenu(document, question), "app_type");

            if (PackageTools.CanFindFilm(question))
            {
                yield return Item(Loc.T("Найти фильм…", "Find a film…"), () => PackageTools.FindFilm(document, question), "mac_film", gesture: PlatformKeys.Command(Key.L));
            }
        }

        yield return Item(isEmpty ? Resources.MakeNonEmpty : Resources.MakeEmpty, () => question.SwitchEmpty.Execute(null), "app_contrast");
    }

    public static IEnumerable<MenuItem> GetPriceItems(QDocument document, IItemViewModel node)
    {
        if (node is ThemeViewModel theme)
        {
            yield return Item(Resources.SortQuestionsByPrice, () => theme.SortQuestions.Execute(null), "app_sort", isEnabled: theme.Questions.Count > 1);
            yield return Item(Resources.ShuffleQuestions, () => theme.ShuffleQuestions.Execute(null), "app_shuffle", isEnabled: theme.Questions.Count > 1);
        }

        var setPrices = node switch
        {
            PackageViewModel package => package.SetCosts,
            RoundViewModel round => round.SetCosts,
            ThemeViewModel owner => owner.SetCosts,
            _ => null
        };

        if (setPrices != null)
        {
            yield return EditorUi.CreateSubmenu(Resources.FillPrices, DocumentMenus.CreatePricesMenu(document, setPrices), "app_sums");
        }
    }

    public static IEnumerable<MenuItem> GetClipboardItems(QDocument document, IItemViewModel node)
    {
        if (node is not PackageViewModel)
        {
            yield return Item(Resources.Cut, () => NodeCommands.Cut(document), "app_cut", gesture: PlatformKeys.Command(Key.X));
            yield return Item(Resources.Copy, () => document.Copy.Execute(null), "app_copy", gesture: PlatformKeys.Command(Key.C));
        }

        // The main window pastes everything else: pictures and files can be added to a question too
        var hasNode = App.Current?.Services.GetService<IClipboardService>() is { } clipboard && NodeCommands.CanPaste(clipboard, node);
        Action paste = hasNode ? () => NodeCommands.Paste(document) : () => App.Current?.MainWindow?.Paste();

        yield return Item(Resources.Paste, paste, "app_paste", gesture: PlatformKeys.Command(Key.V), isEnabled: hasNode || node is QuestionViewModel);

        if (node is not PackageViewModel)
        {
            yield return Item(Loc.T("Дублировать", "Duplicate"), () => NodeCommands.Duplicate(node), gesture: PlatformKeys.Command(Key.D));
        }
    }

    private static IEnumerable<MenuItem> GetMoveItems(IItemViewModel node)
    {
        if (node is PackageViewModel)
        {
            yield break;
        }

        yield return move(Resources.MoveUp, -1, "app_up", Key.Up);
        yield return move(Resources.MoveDown, 1, "app_down", Key.Down);

        MenuItem move(string header, int offset, string icon, Key key) =>
            Item(header, () => NodeCommands.MoveBy(node, offset), icon, "IconMoveBrush", new KeyGesture(key, KeyModifiers.Alt), NodeCommands.CanMoveBy(node, offset));
    }

    private static IEnumerable<MenuItem> GetExpandItems(IItemViewModel node)
    {
        if (node is QuestionViewModel)
        {
            yield return node.IsExpanded
                ? Item(Loc.T("Свернуть", "Collapse"), () => node.IsExpanded = false, "app_collapsed", gesture: new KeyGesture(Key.Left))
                : Item(Loc.T("Развернуть", "Expand"), () => node.IsExpanded = true, "app_expanded", gesture: new KeyGesture(Key.Right));

            yield break;
        }

        var hasChildren = NodeCommands.GetChildren(node) is { Count: > 0 };

        yield return Item(
            Loc.T("Развернуть всё внутри", "Expand all inside"),
            () => NodeCommands.SetExpanded(node, true, true),
            "app_expanded",
            gesture: new KeyGesture(Key.Right, KeyModifiers.Alt),
            isEnabled: hasChildren);

        yield return Item(Loc.T("Свернуть всё внутри", "Collapse all inside"), () => NodeCommands.CollapseNested(node), "app_collapsed", isEnabled: hasChildren);
    }

    public static IEnumerable<MenuItem> GetRemoveItems(QDocument document, IItemViewModel node)
    {
        var header = node switch
        {
            RoundViewModel => Resources.RemoveRound,
            ThemeViewModel => Resources.RemoveTheme,
            QuestionViewModel => Resources.RemoveQuestion,
            _ => null
        };

        if (header != null)
        {
            yield return Item(header, () => document.Delete.Execute(null), "app_delete", "IconRemoveBrush", new KeyGesture(Key.Back));
        }
    }

    public static MenuItem Item(string header, Action action, string? icon = null, string brush = "IconBrush", KeyGesture? gesture = null, bool isEnabled = true)
    {
        var item = EditorUi.CreateMenuItem(header, action, null, gesture, isEnabled);
        item.Icon = icon == null ? null : EditorUi.CreateIcon(icon, 14, brush);
        return item;
    }
}
