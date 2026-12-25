using Avalonia.Controls;
using Avalonia.Input;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Windows.Input;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views;

/// <content>
/// Commands of the active round, theme or question. Buttons of toolbars cannot be reached from the keyboard, so all their commands are repeated here.
/// </content>
internal static partial class MainMenu
{
    private static NativeMenuItem CreateNodeMenu(MainWindow window, MainViewModel viewModel)
    {
        var updates = new List<Action>();

        var menu = Menu(
            Loc.T("Элемент", "Item"),
            command(Loc.T("Добавить вложенный элемент", "Add child item"), node => IsFilled(node) ? node.Add : null),
            command(Loc.T("Добавить соседний элемент", "Add sibling item"), node => node.Owner?.Add),
            action(Loc.T("Дублировать", "Duplicate"), node => node.Owner != null, (_, _) => window.Duplicate(), PlatformKeys.Command(Key.D)),
            action(Loc.T("Переместить выше", "Move up"), node => NodeCommands.CanMoveBy(node, -1), (_, node) => NodeCommands.MoveBy(node, -1)),
            action(Loc.T("Переместить ниже", "Move down"), node => NodeCommands.CanMoveBy(node, 1), (_, node) => NodeCommands.MoveBy(node, 1)),
            new NativeMenuItemSeparator(),
            action(
                Loc.T("Предпросмотр вопроса", "Preview question"),
                node => node is QuestionViewModel && IsFilled(node),
                (document, node) => document.PlayQuestion.Execute(node),
                PlatformKeys.Command(Key.P)),
            Menu(Resources.QuestionType, [.. OptionLists.QuestionTypes.Select(type => option(
                type.Value,
                question => question.TypeName == type.Key,
                (document, question) => DocumentCommands.Edit(document, () => question.TypeName = type.Key)))]),
            Menu(Resources.AnswerType, [.. OptionLists.AnswerTypes.Select(type => option(
                type.Value,
                question => question.Parameters.AnswerType == type.Key,
                (document, question) => DocumentCommands.Edit(document, question.SetAnswerType, type.Key)))]),
            action(
                Loc.T("Найти фильм…", "Find a film…"),
                PackageTools.CanFindFilm,
                (document, node) => PackageTools.FindFilm(document, (QuestionViewModel)node),
                PlatformKeys.Command(Key.L)),
            command(Resources.AddComplexAnswer, node => IsFilled(node) && node is QuestionViewModel { Parameters.HasComplexAnswer: false } question ? question.AddComplexAnswer : null),
            command(Resources.WrongAnswers, node => IsFilled(node) ? (node as QuestionViewModel)?.AddWrongAnswers : null),
            command(Resources.SetAnswerTime, node => IsFilled(node) ? (node as QuestionViewModel)?.SetAnswerTime : null),
            new NativeMenuItemSeparator(),
            command(Resources.Authors, node => GetInfoCommands(node)?.Authors),
            command(Resources.Sources, node => GetInfoCommands(node)?.Sources),
            command(Resources.Comments, node => GetInfoCommands(node)?.Comments),
            command(Resources.ShowmanComments, node => IsFilled(node) ? (node as QuestionViewModel)?.AddShowmanComments : null));

        // The state also depends on the content of the node. The system asks for it before the menu is shown
        menu.Menu!.NeedsUpdate += (_, _) => updates.ForEach(update => update());
        return menu;

        NativeMenuItem action(string header, Func<IItemViewModel, bool> isAvailable, Action<QDocument, IItemViewModel> execute, KeyGesture? gesture = null) => DocumentAction(
            window,
            viewModel,
            header,
            document =>
            {
                if (document.ActiveNode is { } node && isAvailable(node))
                {
                    execute(document, node);
                }
            },
            gesture,
            isAvailable: document => document.ActiveNode is { } node && isAvailable(node),
            updates: updates);

        NativeMenuItem command(string header, Func<IItemViewModel, ICommand?> getCommand) => action(
            header,
            node => getCommand(node)?.CanExecute(null) == true,
            (document, node) => DocumentCommands.Edit(document, getCommand(node)));

        NativeMenuItem option(string header, Func<QuestionViewModel, bool> isSelected, Action<QDocument, QuestionViewModel> select)
        {
            var item = action(header, node => node is QuestionViewModel && IsFilled(node), (document, node) => select(document, (QuestionViewModel)node));
            item.ToggleType = MenuItemToggleType.Radio;
            updates.Add(() => item.IsChecked = viewModel.ActiveDocument?.ActiveNode is QuestionViewModel question && isSelected(question));
            return item;
        }
    }

    /// <summary>
    /// A question marked as empty has nothing to set up: toolbars hide these commands for it too.
    /// </summary>
    private static bool IsFilled(IItemViewModel node) => node is not QuestionViewModel { Model.Price: Question.InvalidPrice };

    /// <summary>
    /// Gets commands which add missing information to the node.
    /// </summary>
    private static (ICommand Authors, ICommand Sources, ICommand Comments)? GetInfoCommands(IItemViewModel node)
    {
        return node switch
        {
            _ when !IsFilled(node) => null,
            PackageViewModel package => get(package),
            RoundViewModel round => get(round),
            ThemeViewModel theme => get(theme),
            QuestionViewModel question => get(question),
            _ => null
        };

        static (ICommand Authors, ICommand Sources, ICommand Comments) get<T>(ItemViewModel<T> item) where T : InfoOwner => (item.AddAuthors, item.AddSources, item.AddComments);
    }
}
