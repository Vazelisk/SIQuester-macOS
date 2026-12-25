using Avalonia.Controls;
using Avalonia.Input;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.Properties;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.PlatformSpecific;
using System.Windows.Input;

namespace SIQuester.Mac.Views;

/// <summary>
/// Creates menus of the document page. Menus are filled when they are opened, so they always show the current state.
/// </summary>
internal static class DocumentMenus
{
    /// <summary>
    /// Number of package images offered directly in the logo menu.
    /// </summary>
    private const int MaxLogoImages = 15;

    /// <summary>
    /// Shows a menu when the button is clicked.
    /// </summary>
    public static void Attach(Button button, Func<IEnumerable<Control>> createItems)
    {
        var flyout = new DocumentMenuFlyout();
        flyout.Opening += (_, _) => flyout.Add(createItems());
        button.Flyout = flyout;
    }

    /// <summary>
    /// Creates an item. The text being typed is written before the action is executed.
    /// </summary>
    public static MenuItem Item(string header, Action action, string? hint = null, string? icon = null, KeyGesture? gesture = null, bool isEnabled = true)
    {
        // Names of files and nodes can contain underscores, but in menus they mark access keys
        var item = EditorUi.CreateMenuItem(header.Replace("_", "__"), action, icon, gesture, isEnabled);
        ToolTip.SetTip(item, hint);
        return item;
    }

    public static MenuItem Item(string header, ICommand command, string? hint = null, string? icon = null, KeyGesture? gesture = null) =>
        Item(header, () => EditCommands.Execute(command), hint, icon, gesture, command.CanExecute(null));

    /// <summary>
    /// Creates an item which is marked when its option is selected.
    /// </summary>
    public static MenuItem Option(string header, bool isSelected, Action select)
    {
        var item = Item(header, select);
        item.ToggleType = MenuItemToggleType.Radio;
        item.IsChecked = isSelected;
        return item;
    }

    #region Document toolbar

    public static IEnumerable<Control> CreateSaveMenu(QDocument document) =>
    [
        Item(Resources.SaveAs, document.SaveAs, gesture: PlatformKeys.Command(Key.S, KeyModifiers.Shift)),
        Item(Resources.SaveAsTemplate, document.SaveAsTemplate),
        new Separator(),
        Item(Loc.T("Таблица (PDF)…", "Table (PDF)…"), document.ExportTable),
        Item(
            Loc.T("Таблица для редактирования (CSV)…", "Editable table (CSV)…"),
            () => PackageWizards.ExportToTable(document),
            Loc.T("Вопросы можно изменить в Numbers или Excel, а затем загрузить мастером «Пакет из таблицы»", "Questions can be edited in Numbers or Excel and loaded with the \"Package from table\" wizard")),
        Item("YAML…", document.ExportYaml),
        new Separator(),
        Item(Resources.SelectThemes, document.SelectThemes, Resources.SelectThemesHint),
    ];

    public static IEnumerable<Control> CreateActionsMenu(QDocument document)
    {
        var window = App.Current?.MainWindow;

        return
        [
            Item(Resources.Cut, () => Cut(document), null, "app_cut", PlatformKeys.Command(Key.X), IsTextFocused || DocumentCommands.CanCutNode(document)),
            Item(Resources.Copy, () => window?.Copy(), null, "app_copy", PlatformKeys.Command(Key.C)),
            Item(Resources.Paste, () => window?.Paste(), null, "app_paste", PlatformKeys.Command(Key.V)),
            new Separator(),
            Item(Resources.ConvertToCompSI, document.ConvertToCompTvSI, Resources.ConvertToCompSIHint),
            Item(Resources.ConvertToCompSISimple, document.ConvertToCompTvSISimple, Resources.ConvertToCompSISimpleHint),
            Item(Resources.ConvertToSportSI, document.ConvertToSportSI, Resources.ConvertToSportSIHint),
            Item(Resources.ConvertToMillionaire, document.ConvertToMillionaire, Resources.ConvertToMillionaireHint),
            Item(Resources.Wikify, document.Wikify, Resources.WikifyHint, "app_wiki"),
            new Separator(),
            Item(Resources.AttachPackage, document.ImportSiq, Resources.AttachPackageHint, "app_import"),
            new Separator(),
            Item(Resources.CollapseAllMedia, document.CollapseAllMedia),
            Item(Resources.ExpandAllMedia, document.ExpandAllMedia),
            Item(Resources.DownloadAllExternalMedia, document.DownloadAllExternalMedia),
        ];
    }

    private static bool IsTextFocused => App.Current?.MainWindow?.FocusManager?.GetFocusedElement() is TextBox;

    /// <summary>
    /// Cuts the selected text or, when a text is not being edited, the active node.
    /// </summary>
    private static void Cut(QDocument document)
    {
        if (IsTextFocused)
        {
            App.Current?.MainWindow?.Cut();
        }
        else
        {
            DocumentCommands.CutNode(document);
        }
    }

    public static IEnumerable<Control> CreateViewMenu() =>
        CreateOptions(
            AppSettings.Default.View,
            value => AppSettings.Default.View = value,
            (ViewMode.TreeFull, Resources.ViewModeTree),
            (ViewMode.Flat, Resources.ViewModeFlat));

    public static IEnumerable<Control> CreateScaleMenu() =>
        CreateOptions(
            AppSettings.Default.FlatScale,
            value => AppSettings.Default.FlatScale = value,
            (FlatScale.Round, Loc.T("Раунды", "Rounds")),
            (FlatScale.Theme, Loc.T("Темы", "Themes")),
            (FlatScale.Question, Loc.T("Вопросы", "Questions")));

    public static IEnumerable<Control> CreateEditModeMenu() =>
        CreateOptions(
            AppSettings.Default.Edit,
            value => AppSettings.Default.Edit = value,
            (EditMode.None, Resources.EditMode_ReadOnly),
            (EditMode.FixedPanel, Resources.EditMode_FixedPanel),
            (EditMode.FloatPanel, Resources.EditMode_FloatPanel));

    private static IEnumerable<Control> CreateOptions<T>(T current, Action<T> select, params (T Value, string Title)[] options) =>
        options.Select(option => Option(option.Title, Equals(option.Value, current), () => select(option.Value)));

    #endregion

    #region Context toolbar

    /// <summary>
    /// Creates a menu which assigns prices to all questions of the node.
    /// </summary>
    public static IEnumerable<Control> CreatePricesMenu(QDocument document, ICommand setCosts) =>
    [
        .. AppSettings.Default.CostSetters.Select(setter => Item(
            $"{setter.BaseValue} +{setter.Increment}",
            () => DocumentCommands.Edit(document, setCosts, setter))),
        new Separator(),
        Item(Loc.T("Массовое редактирование…", "Bulk edit…"), () => OpenTool(document, PackageTools.OpenBulkEdit)),
    ];

    public static IEnumerable<Control> CreateQuestionTypeMenu(QDocument document, QuestionViewModel question)
    {
        foreach (var (type, name) in OptionLists.QuestionTypes)
        {
            yield return Option(name, question.TypeName == type, () => DocumentCommands.Edit(document, () => question.TypeName = type));
        }

        var isUnknown = !OptionLists.QuestionTypes.ContainsKey(question.TypeName);

        // The empty key opens the editor of a custom type
        yield return Option(
            isUnknown && question.TypeName != "?" ? $"{ViewModel.Properties.Resources.OtherTypeQuestion} ({question.TypeName})" : ViewModel.Properties.Resources.OtherTypeQuestion,
            isUnknown,
            () =>
            {
                if (!isUnknown)
                {
                    DocumentCommands.Edit(document, question.SetQuestionType, "");
                }
            });
    }

    public static IEnumerable<Control> CreateAnswerTypeMenu(QDocument document, QuestionViewModel question) =>
        OptionLists.AnswerTypes.Select(type => Option(
            type.Value,
            question.Parameters.AnswerType == type.Key,
            () => DocumentCommands.Edit(document, question.SetAnswerType, type.Key)));

    /// <summary>
    /// Creates a menu which selects a package logo: a new file or one of package images.
    /// </summary>
    public static IEnumerable<Control> CreateLogoMenu(PackageViewModel package)
    {
        yield return Item(ViewModel.Properties.Resources.File, () => SelectLogoFile(package));

        var images = package.Document.Images;

        if (images.Files.Count == 0)
        {
            yield break;
        }

        yield return new Separator();
        var logo = package.Model.LogoItem?.Value;

        foreach (var image in images.Files.OrderBy(file => file.Name, FileNameComparer.Instance).Take(MaxLogoImages))
        {
            yield return Option(image.Name, image.Name == logo, () => DocumentCommands.Edit(package.Document, package.SelectLogo, image));
        }

        if (images.Files.Count > MaxLogoImages)
        {
            // Packages contain hundreds of images. The side panel has a filter and the same command in the menu of an image
            yield return Item(
                string.Format(Loc.T("Все изображения ({0})…", "All images ({0})…"), images.Files.Count),
                () => package.Document.NavigateToStorageItem(images, images.Files.FirstOrDefault(file => file.Name == logo)),
                Loc.T("Выбрать в боковой панели: команда «Сделать логотипом пакета» в меню изображения", "Select in the side panel: \"Use as package logo\" in the image menu"));
        }
    }

    private static void SelectLogoFile(PackageViewModel package)
    {
        EditCommands.Flush();

        // The command of the view model asks for a file itself, but then the file and the logo are two undo steps
        var files = PlatformManager.Instance.ShowMediaOpenUI(CollectionNames.ImagesStorageName, !package.HasQualityControl, false);

        if (files is { Length: > 0 })
        {
            DocumentCommands.Edit(package.Document, () => package.SelectLogo.Execute(package.Document.Images.AddFile(files[0])));
        }
    }

    /// <summary>
    /// Creates a menu with additional commands for answers.
    /// </summary>
    public static IEnumerable<Control> CreateAnswersMenu(QDocument document, AnswersViewModel answers)
    {
        // The state is calculated when another answer is selected, but the text could be changed since then
        answers.UpdateAnswersCommands();

        return
        [
            edit(Resources.SelectedToNewAnswer, answers.ToNewAnswer),
            edit(Resources.SelectedToNewSource, answers.ToNewSource),
            edit(Resources.SelectedToNewComment, answers.ToNewComment),
            new Separator(),
            edit(Resources.LastWordToNewAnswer, answers.AnswerSpecial1),
            edit(Resources.BracketsContentToComment, answers.AnswerSpecial2),
            edit(Resources.DuplicateAnd, answers.AnswerSpecial3),
        ];

        MenuItem edit(string header, ICommand command) =>
            Item(header, () => DocumentCommands.Edit(document, command), isEnabled: command.CanExecute(null));
    }

    /// <summary>
    /// Creates a menu which replaces the current author or source with a link to the package directory.
    /// </summary>
    public static IEnumerable<Control> CreateLinksMenu(QDocument document, LinksViewModel links)
    {
        var entries = links is AuthorsViewModel ? document.Authors.Collection.Cast<object>() : document.Sources.Collection;

        return entries.Select(entry => Item(
            entry.ToString() is { Length: > 0 } title ? title : Resources.Empty,
            () => DocumentCommands.Edit(document, () =>
            {
                if (links.Count == 0)
                {
                    links.Add("");
                }

                if (links.CurrentPosition < 0 || links.CurrentPosition >= links.Count)
                {
                    links.CurrentPosition = links.Count - 1;
                }

                links.LinkItem.Execute(entry);
            })));
    }

    #endregion

    /// <summary>
    /// Opens a tool for the whole package.
    /// </summary>
    public static void OpenTool(QDocument document, Action<QDocument> open)
    {
        EditCommands.Flush();
        open(document);
    }
}
