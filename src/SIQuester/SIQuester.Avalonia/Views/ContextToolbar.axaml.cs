using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views;

/// <summary>
/// Shows commands of the active node (the first row) and of the list which is being edited inside it (the second row).
/// </summary>
/// <remarks>
/// The original editor shows them on a semi-transparent panel floating over the document, which covers other questions.
/// Buttons do not take the focus, so the edited list and the caret stay where they are.
/// </remarks>
public sealed partial class ContextToolbar : UserControl
{
    private QDocument? Document => DataContext as QDocument;

    public ContextToolbar() => InitializeComponent();

    #region Converters

    /// <summary>
    /// Question price to a flag: the question is not empty.
    /// </summary>
    public static IValueConverter IsNotEmpty { get; } = new FuncValueConverter<int, bool>(price => price != Question.InvalidPrice);

    /// <summary>
    /// Question price to a hint of the command which makes the question empty and back.
    /// </summary>
    public static IValueConverter SwitchEmptyHint { get; } =
        new FuncValueConverter<int, string>(price => price == Question.InvalidPrice ? Strings.MakeNonEmpty : Strings.MakeEmpty);

    /// <summary>
    /// List of content items to its title.
    /// </summary>
    public static IValueConverter ContentTitle { get; } = new FuncValueConverter<ContentItemsViewModel?, string>(content => content switch
    {
        null => "",
        { IsTopLevel: false } => Loc.T("Вариант ответа", "Answer option"),
        _ when content.Owner.Parameters.TryGetValue(QuestionParameterNames.Answer, out var answer) && answer.ContentValue == content => Loc.T("Сложный ответ", "Complex answer"),
        _ => Loc.T("Содержимое вопроса", "Question content")
    });

    /// <summary>
    /// Flag of right answers to the title of the list.
    /// </summary>
    public static IValueConverter AnswersTitle { get; } =
        new FuncValueConverter<bool, string>(isRight => isRight ? Loc.T("Правильные ответы", "Right answers") : Strings.WrongAnswers);

    /// <summary>
    /// List of authors or sources to its title.
    /// </summary>
    public static IValueConverter LinksTitle { get; } =
        new FuncValueConverter<LinksViewModel?, string>(links => links is AuthorsViewModel ? Strings.Authors : Strings.Sources);

    /// <summary>
    /// The package directory contains authors or sources which can be linked. Values: edited list, number of authors, number of sources.
    /// </summary>
    public static IMultiValueConverter HasLinks { get; } = new FuncMultiValueConverter<object?, bool>(values =>
        values.ToArray() is [LinksViewModel links, int authors, int sources] && (links is AuthorsViewModel ? authors : sources) > 0);

    #endregion

    /// <summary>
    /// The original command puts the copy at the end of the list with the old price: there would be two questions for 100 in the theme.
    /// The menu and the keyboard insert it after the original one, and prices stay in order.
    /// </summary>
    private void OnDuplicateClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: IItemViewModel node })
        {
            NodeCommands.Duplicate(node);
        }
    }

    #region Menus

    /// <summary>
    /// Fills the menu for the node or the list to which its button belongs.
    /// </summary>
    private void Fill<T>(object? sender, Func<QDocument, T, IEnumerable<Control>> create) where T : class
    {
        if (sender is DocumentMenuFlyout { Target.DataContext: T target } flyout && Document is { } document)
        {
            flyout.Add(create(document, target));
        }
    }

    private void OnPricesMenuOpening(object? sender, EventArgs e) => Fill<IItemViewModel>(sender, (document, node) => node switch
    {
        PackageViewModel package => DocumentMenus.CreatePricesMenu(document, package.SetCosts),
        RoundViewModel round => DocumentMenus.CreatePricesMenu(document, round.SetCosts),
        ThemeViewModel theme => DocumentMenus.CreatePricesMenu(document, theme.SetCosts),
        _ => []
    });

    private void OnLogoMenuOpening(object? sender, EventArgs e) => Fill<PackageViewModel>(sender, (_, package) => DocumentMenus.CreateLogoMenu(package));

    private void OnQuestionTypeMenuOpening(object? sender, EventArgs e) => Fill<QuestionViewModel>(sender, DocumentMenus.CreateQuestionTypeMenu);

    private void OnAnswerTypeMenuOpening(object? sender, EventArgs e) => Fill<QuestionViewModel>(sender, DocumentMenus.CreateAnswerTypeMenu);

    private void OnAnswersMenuOpening(object? sender, EventArgs e) => Fill<AnswersViewModel>(sender, DocumentMenus.CreateAnswersMenu);

    private void OnLinksMenuOpening(object? sender, EventArgs e) => Fill<LinksViewModel>(sender, DocumentMenus.CreateLinksMenu);

    private void OnMediaMenuOpening(object? sender, EventArgs e)
    {
        if (sender is DocumentMenuFlyout { Target: { Tag: string contentType, DataContext: IContentCollection target } } flyout && Document is { } document)
        {
            MediaPicker.FillMenu(flyout, target, contentType, document);
        }
    }

    #endregion
}
