using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Utils;
using Utils.Commands;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views;

/// <summary>
/// Builds the system menu bar.
/// </summary>
internal static partial class MainMenu
{
    /// <summary>
    /// Creates menus for the application and its main window.
    /// </summary>
    public static void Attach(MainWindow window, MainViewModel viewModel)
    {
        if (Application.Current != null && NativeMenu.GetMenu(Application.Current) is { } applicationMenu)
        {
            FillApplicationMenu(applicationMenu, viewModel);
        }

        NativeMenu.SetMenu(window,
        [
            CreateFileMenu(window, viewModel),
            CreateEditMenu(window, viewModel),
            CreateNodeMenu(window, viewModel),
            CreatePackageMenu(window, viewModel),
            CreateToolsMenu(window, viewModel),
            CreateViewMenu(viewModel),
            CreateWindowMenu(window),
            CreateHelpMenu(viewModel),
        ]);
    }

    /// <summary>
    /// Finds an enabled command of the system menu by its shortcut.
    /// </summary>
    /// <param name="window">Active window. Only the main window has its own menus, for others the menu with the application name is shown.</param>
    /// <param name="e">Pressed keys.</param>
    public static NativeMenuItem? Find(TopLevel? window, KeyEventArgs e)
    {
        return new[] { window == null ? null : NativeMenu.GetMenu(window), Application.Current == null ? null : NativeMenu.GetMenu(Application.Current) }
            .OfType<NativeMenu>()
            .SelectMany(GetItems)
            .FirstOrDefault(item => item.IsEnabled && item.Gesture?.Matches(e) == true);

        static IEnumerable<NativeMenuItem> GetItems(NativeMenu menu) =>
            menu.Items.OfType<NativeMenuItem>().SelectMany(item => item.Menu == null ? [item] : GetItems(item.Menu));
    }

    /// <summary>
    /// Fills the menu with the application name. The menu itself must not be replaced: it has already been exported to the system.
    /// </summary>
    /// <remarks>
    /// Standard items are created here because those provided by Avalonia are always in English.
    /// </remarks>
    private static void FillApplicationMenu(NativeMenu menu, MainViewModel viewModel)
    {
        menu.Items.Clear();

        foreach (var item in new NativeMenuItemBase[]
        {
            WindowItem(Loc.T("О программе SIQuester", "About SIQuester"), viewModel.About),
            new NativeMenuItemSeparator(),
            WindowItem(Loc.T("Настройки…", "Settings…"), viewModel.SetSettings, PlatformKeys.Command(Key.OemComma)),
            new NativeMenuItemSeparator(),
            Item(Loc.T("Скрыть SIQuester", "Hide SIQuester"), () => MacNative.SendToApplication("hide:"), PlatformKeys.Command(Key.H)),
            Item(Loc.T("Скрыть остальные", "Hide Others"), () => MacNative.SendToApplication("hideOtherApplications:"), PlatformKeys.Command(Key.H, KeyModifiers.Alt)),
            Item(Loc.T("Показать все", "Show All"), () => MacNative.SendToApplication("unhideAllApplications:")),
            new NativeMenuItemSeparator(),
            Item(Loc.T("Завершить SIQuester", "Quit SIQuester"), Quit, PlatformKeys.Command(Key.Q)),
        })
        {
            menu.Items.Add(item);
        }
    }

    /// <summary>
    /// Creates an item which opens a tab of the main window. The menu of the application is available while a dialog blocks the window,
    /// and the user would not see or be able to use the opened tab.
    /// </summary>
    private static NativeMenuItem WindowItem(string header, ICommand command, KeyGesture? gesture = null) => Item(
        header,
        () =>
        {
            if (App.Current?.PlatformManager.HasDialog != true)
            {
                command.Execute(null);
            }
        },
        gesture);

    private static void Quit() => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.TryShutdown();

    private static NativeMenuItem CreateWindowMenu(MainWindow window) => Menu(
        Loc.T("Окно", "Window"),
        Item(Loc.T("Свернуть", "Minimize"), () => window.WindowState = WindowState.Minimized, PlatformKeys.Command(Key.M)),
        Item(
            Loc.T("Изменить масштаб", "Zoom"),
            () => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
        new NativeMenuItemSeparator(),
        Item(Loc.T("Следующая вкладка", "Next tab"), () => window.SelectNextTab(1), new KeyGesture(Key.Tab, KeyModifiers.Control)),
        Item(Loc.T("Предыдущая вкладка", "Previous tab"), () => window.SelectNextTab(-1), new KeyGesture(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift)));

    private static NativeMenuItem Menu(string header, params NativeMenuItemBase[] items)
    {
        var menu = new NativeMenu();

        foreach (var item in items)
        {
            menu.Add(item);
        }

        return new NativeMenuItem(header) { Menu = menu };
    }

    private static NativeMenuItem Item(string header, Action action, KeyGesture? gesture = null)
    {
        var item = new NativeMenuItem(header) { Gesture = gesture };

        item.Click += (_, _) =>
        {
            // The application menu stays available while a system panel (open, save) is shown over the window
            if (!SyncRunner.IsRunning)
            {
                Dispatcher.UIThread.Post(action); // Posted: the menu must be closed before a command opens a dialog
            }
        };

        return item;
    }

    private static NativeMenuItem Item(string header, ICommand command, KeyGesture? gesture = null, object? parameter = null) =>
        Item(
            header,
            () =>
            {
                if (command.CanExecute(parameter))
                {
                    command.Execute(parameter);
                }
            },
            gesture);

    /// <summary>
    /// Creates an item for a command of the active document. The item is enabled only when a document is active and is not covered by a dialog.
    /// </summary>
    /// <param name="isAllowedInDialog">Can the command be executed while a dialog covers the document.</param>
    private static NativeMenuItem DocumentItem(
        MainWindow window,
        MainViewModel viewModel,
        string header,
        Func<QDocument, ICommand?> commandSelector,
        KeyGesture? gesture = null,
        bool isAllowedInDialog = false) =>
        DocumentAction(
            window,
            viewModel,
            header,
            document =>
            {
                var command = commandSelector(document);

                if (command?.CanExecute(null) == true)
                {
                    command.Execute(null);
                }
            },
            gesture,
            isAllowedInDialog);

    private static NativeMenuItem DocumentAction(
        MainWindow window,
        MainViewModel viewModel,
        string header,
        Action<QDocument> action,
        KeyGesture? gesture = null,
        bool isAllowedInDialog = false,
        Func<QDocument, bool>? isAvailable = null,
        ICollection<Action>? updates = null)
    {
        var item = Item(
            header,
            () =>
            {
                if (viewModel.ActiveDocument is { } document && (isAllowedInDialog || document.Dialog == null))
                {
                    window.FlushEditing();
                    action(document);
                }
            },
            gesture);

        QDocument? document = null;

        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ActiveDocument))
            {
                update();
            }
        };

        update();
        updates?.Add(update);
        return item;

        void update()
        {
            document?.PropertyChanged -= onDocumentChanged;
            document = viewModel.ActiveDocument;
            document?.PropertyChanged += onDocumentChanged;

            // An enabled item which does nothing looks like an error
            item.IsEnabled = document != null && (isAllowedInDialog || document.Dialog == null) && isAvailable?.Invoke(document) != false;
        }

        void onDocumentChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(QDocument.Dialog) || (isAvailable != null && e.PropertyName == nameof(QDocument.ActiveNode)))
            {
                update();
            }
        }
    }

    private static NativeMenuItem CreateFileMenu(MainWindow window, MainViewModel viewModel) => Menu(
        Loc.T("Файл", "File"),
        Item(Loc.T("Новый пакет…", "New package…"), viewModel.New, PlatformKeys.Command(Key.N)),
        Item(Loc.T("Открыть…", "Open…"), viewModel.Open, PlatformKeys.Command(Key.O)),
        CreateRecentMenu(viewModel),
        new NativeMenuItemSeparator(),
        Menu(
            Resources.Import,
            Item(Resources.ImportText, viewModel.ImportTxt),
            Item(Resources.ImportXml, viewModel.ImportXml),
            Item("YAML…", viewModel.ImportYaml),
            Item(Resources.ImportDB, viewModel.ImportBase),
            Item(Resources.ImportSIStorage, viewModel.ImportFromSIStore)),
        Item(Resources.ToolTipFileSearch, viewModel.SearchFolder, PlatformKeys.Command(Key.F, KeyModifiers.Shift)),
        new NativeMenuItemSeparator(),
        DocumentItem(window, viewModel, Loc.T("Сохранить", "Save"), document => document.Save, PlatformKeys.Command(Key.S), isAllowedInDialog: true),
        DocumentItem(window, viewModel, Loc.T("Сохранить как…", "Save as…"), document => document.SaveAs, PlatformKeys.Command(Key.S, KeyModifiers.Shift), isAllowedInDialog: true),
        Item(Loc.T("Сохранить все", "Save all"), () => SaveAll(window, viewModel), PlatformKeys.Command(Key.S, KeyModifiers.Alt)),
        DocumentItem(window, viewModel, Resources.SaveAsTemplate, document => document.SaveAsTemplate),
        new NativeMenuItemSeparator(),
        Menu(
            Resources.Export,
            DocumentItem(window, viewModel, Resources.ExportFormatsDinabank, document => document.ExportDinabank),
            DocumentItem(window, viewModel, Resources.ExportFormatsDb, document => document.ExportBase),
            DocumentItem(window, viewModel, Loc.T("Таблица (PDF)…", "Table (PDF)…"), document => document.ExportTable),
            DocumentAction(window, viewModel, Loc.T("Таблица для редактирования (CSV)…", "Editable table (CSV)…"), PackageWizards.ExportToTable),
            DocumentItem(window, viewModel, "YAML…", document => document.ExportYaml),
            DocumentItem(window, viewModel, Loc.T("Изображение пакета…", "Package image…"), document => document.ExportPreview)),
        new NativeMenuItemSeparator(),
        Item(Loc.T("Закрыть вкладку", "Close tab"), window.CloseActive, PlatformKeys.Command(Key.W)));

    private static void SaveAll(MainWindow window, MainViewModel viewModel)
    {
        window.FlushEditing();
        viewModel.SaveAll.Execute(null);
    }

    private static NativeMenuItem CreateRecentMenu(MainViewModel viewModel)
    {
        var menu = new NativeMenu();
        var item = new NativeMenuItem(Resources.OpenRecent) { Menu = menu };
        var files = viewModel.Settings.History.Files;

        void fill()
        {
            menu.Items.Clear();

            foreach (var file in files)
            {
                menu.Add(Item(Path.GetFileName(file), () => App.Current?.OpenFile(file)));
            }

            item.IsEnabled = files.Count > 0;
        }

        ((INotifyCollectionChanged)files).CollectionChanged += (_, _) => Dispatcher.UIThread.Post(fill);
        fill();
        return item;
    }

    private static NativeMenuItem CreateEditMenu(MainWindow window, MainViewModel viewModel) => Menu(
        Loc.T("Правка", "Edit"),
        Item(Loc.T("Отменить", "Undo"), window.Undo, PlatformKeys.Command(Key.Z)),
        Item(Loc.T("Повторить", "Redo"), window.Redo, PlatformKeys.Command(Key.Z, KeyModifiers.Shift)),
        new NativeMenuItemSeparator(),
        Item(Loc.T("Вырезать", "Cut"), window.Cut, PlatformKeys.Command(Key.X)),
        Item(Loc.T("Копировать", "Copy"), window.Copy, PlatformKeys.Command(Key.C)),
        Item(Loc.T("Вставить", "Paste"), window.Paste, PlatformKeys.Command(Key.V)),
        Item(Loc.T("Выделить все", "Select all"), window.SelectAll, PlatformKeys.Command(Key.A)),
        DocumentAction(window, viewModel, Loc.T("Удалить элемент", "Delete item"), _ => window.DeleteActive(), PlatformKeys.Command(Key.Back)),
        new NativeMenuItemSeparator(),
        DocumentAction(window, viewModel, Loc.T("Найти в пакете", "Find in package"), _ => DocumentCommands.FocusSearch(window), PlatformKeys.Command(Key.F), isAllowedInDialog: true),
        DocumentItem(window, viewModel, Loc.T("Следующее совпадение", "Next match"), document => document.NextSearchResult, PlatformKeys.Command(Key.G)),
        DocumentItem(window, viewModel, Loc.T("Предыдущее совпадение", "Previous match"), document => document.PreviousSearchResult, PlatformKeys.Command(Key.G, KeyModifiers.Shift)),
        DocumentAction(window, viewModel, Loc.T("Найти и заменить…", "Find and replace…"), PackageTools.OpenReplace, PlatformKeys.Command(Key.F, KeyModifiers.Alt)));

    private static NativeMenuItem CreatePackageMenu(MainWindow window, MainViewModel viewModel) => Menu(
        Loc.T("Пакет", "Package"),
        DocumentItem(window, viewModel, Resources.AttachPackage, document => document.ImportSiq),
        DocumentItem(window, viewModel, Resources.SelectThemes, document => document.SelectThemes),
        DocumentItem(window, viewModel, Resources.Wikify, document => document.Wikify),
        DocumentItem(window, viewModel, Resources.DownloadAllExternalMedia, document => document.DownloadAllExternalMedia),
        new NativeMenuItemSeparator(),
        DocumentItem(window, viewModel, Resources.ConvertToCompSI, document => document.ConvertToCompTvSI),
        DocumentItem(window, viewModel, Resources.ConvertToCompSISimple, document => document.ConvertToCompTvSISimple),
        DocumentItem(window, viewModel, Resources.ConvertToSportSI, document => document.ConvertToSportSI),
        DocumentItem(window, viewModel, Resources.ConvertToMillionaire, document => document.ConvertToMillionaire));

    private static NativeMenuItem CreateToolsMenu(MainWindow window, MainViewModel viewModel) => Menu(
        Loc.T("Инструменты", "Tools"),
        DocumentAction(window, viewModel, Loc.T("Массовое редактирование…", "Bulk edit…"), PackageTools.OpenBulkEdit, PlatformKeys.Command(Key.E)),
        DocumentAction(window, viewModel, Loc.T("Проверить пакет…", "Check package…"), PackageTools.OpenValidation, PlatformKeys.Command(Key.K)),
        DocumentAction(window, viewModel, Loc.T("Уменьшить размер медиа…", "Reduce media size…"), PackageTools.OpenMediaOptimizer),
        DocumentAction(window, viewModel, Loc.T("Кадры из видео…", "Frames from video…"), FrameGrabber.Open, PlatformKeys.Command(Key.K, KeyModifiers.Shift)),
        new NativeMenuItemSeparator(),
        Item(Loc.T("Мастер: пакет из папки с медиа…", "Wizard: package from media folder…"), PackageWizards.OpenMediaFolderWizard),
        Item(Loc.T("Мастер: пакет из таблицы…", "Wizard: package from table…"), PackageWizards.OpenTableImport));

    private static NativeMenuItem CreateViewMenu(MainViewModel viewModel)
    {
        var settings = viewModel.Settings;

        return Menu(
            Loc.T("Вид", "View"),
            Option(settings, Resources.ViewModeTree, () => settings.View != ViewMode.Flat, () => settings.View = ViewMode.TreeFull, PlatformKeys.Command(Key.D1)),
            Option(settings, Resources.ViewModeFlat, () => settings.View == ViewMode.Flat, () => settings.View = ViewMode.Flat, PlatformKeys.Command(Key.D2)),
            new NativeMenuItemSeparator(),
            Menu(
                Loc.T("Расположение плиток", "Layout of tiles"),
                Option(settings, Resources.Table, () => settings.FlatLayoutMode == FlatLayoutMode.Table, () => settings.FlatLayoutMode = FlatLayoutMode.Table),
                Option(settings, Resources.List, () => settings.FlatLayoutMode == FlatLayoutMode.List, () => settings.FlatLayoutMode = FlatLayoutMode.List)),
            Menu(
                Loc.T("Правка в плитках", "Editing in tiles"),
                Option(settings, Resources.EditMode_ReadOnly, () => settings.Edit == EditMode.None, () => settings.Edit = EditMode.None),
                Option(settings, Resources.EditMode_FixedPanel, () => settings.Edit == EditMode.FixedPanel, () => settings.Edit = EditMode.FixedPanel),
                Option(settings, Resources.EditMode_FloatPanel, () => settings.Edit == EditMode.FloatPanel, () => settings.Edit = EditMode.FloatPanel)),
            new NativeMenuItemSeparator(),
            Option(settings, Resources.ThemeOptionLight, () => settings.Theme == ThemeOption.Light, () => settings.Theme = ThemeOption.Light),
            Option(settings, Resources.ThemeOptionDark, () => settings.Theme == ThemeOption.Dark, () => settings.Theme = ThemeOption.Dark),
            Option(settings, Resources.ThemeOptionDarkGray, () => settings.Theme == ThemeOption.DarkGray, () => settings.Theme = ThemeOption.DarkGray));
    }

    /// <summary>
    /// Creates an item for a value of a setting. The current value is marked.
    /// </summary>
    private static NativeMenuItem Option(AppSettings settings, string header, Func<bool> isSelected, Action select, KeyGesture? gesture = null)
    {
        var item = Item(header, select, gesture);
        item.ToggleType = MenuItemToggleType.Radio;
        item.IsChecked = isSelected();
        settings.PropertyChanged += (_, _) => item.IsChecked = isSelected();
        return item;
    }

    private static NativeMenuItem CreateHelpMenu(MainViewModel viewModel) => Menu(
        Loc.T("Справка", "Help"),
        Item(Resources.HowToUse, viewModel.Help, new KeyGesture(Key.F1)),
        Item(Loc.T("Справка SIQuester для Windows (PDF)…", "Help of SIQuester for Windows (PDF)…"), () => App.Current?.PlatformManager.ShowOriginalHelp()),
        Item(Loc.T("Сайт автора SIQuester…", "Site of the SIQuester author…"), viewModel.Feedback), // Problems of this version are not reported there
        Item(Resources.Donate, viewModel.Donate),
        new NativeMenuItemSeparator(),
        Item(Loc.T("Папка с журналами", "Logs folder"), () => Browser.Open(AppEnvironment.LogFolder)),
        Item(Resources.About, viewModel.About));

    /// <summary>
    /// Fills the "Import" button menu.
    /// </summary>
    public static void FillImportMenu(MenuFlyout flyout, MainViewModel viewModel)
    {
        flyout.Items.Clear();
        flyout.Items.Add(new MenuItem { Header = Resources.ImportText, Command = viewModel.ImportTxt });
        flyout.Items.Add(new MenuItem { Header = Resources.ImportXml, Command = viewModel.ImportXml });
        flyout.Items.Add(new MenuItem { Header = "YAML…", Command = viewModel.ImportYaml });
        flyout.Items.Add(new MenuItem { Header = Resources.ImportDB, Command = viewModel.ImportBase });
        flyout.Items.Add(new MenuItem { Header = Resources.ImportSIStorage, Command = viewModel.ImportFromSIStore });
    }

    /// <summary>
    /// Fills the "Wizards" button menu.
    /// </summary>
    public static void FillWizardMenu(MenuFlyout flyout)
    {
        flyout.Items.Clear();

        flyout.Items.Add(new MenuItem
        {
            Header = Loc.T("Пакет из папки с медиа…", "Package from media folder…"),
            Command = new SimpleCommand(_ => PackageWizards.OpenMediaFolderWizard())
        });

        flyout.Items.Add(new MenuItem
        {
            Header = Loc.T("Пакет из таблицы…", "Package from table…"),
            Command = new SimpleCommand(_ => PackageWizards.OpenTableImport())
        });
    }
}
