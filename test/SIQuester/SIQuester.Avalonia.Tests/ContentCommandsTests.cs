using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Player;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Content list: commands of the context menu, pasting, export of files, saving.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContentCommandsTests
{
    private static async Task<(EditorHost host, ContentItemsView view)> StartAsync()
    {
        var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        return (host, await host.ShowAsync(new ContentItemsView(), host.Body));
    }

    /// <summary>
    /// Executes a command from the context menu of the item. The menu does not change the selection.
    /// </summary>
    private static async Task ExecuteAsync(EditorHost host, ContentItemsView view, int index, string command)
    {
        host.ClickMenu(ContentMenus.CreateItemMenu(view, view.ItemViews[index]), command);
        await host.LayoutAsync();
    }

    private static string[] GetNumbers(EditorHost host) => [.. host.Body.Select(item => Path.GetFileNameWithoutExtension(item.Model.Value).Replace("film01_", ""))];

    #region Menu

    [AvaloniaTest]
    public async Task Order_IsChanged_FromMenu()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        // A single selected picture means the whole sequence: "from hard to easy" becomes "from easy to hard"
        EditorHost.Click(view.ItemViews[2]);
        await ExecuteAsync(host, view, 2, "Порядок/Обратный");
        Assert.That(GetNumbers(host), Is.EqualTo(new[] { "6", "5", "4", "3", "2", "1" }));

        await ExecuteAsync(host, view, 3, "Порядок/По имени файла");
        Assert.That(host.GetXml(), Is.EqualTo(before));

        // Only selected pictures change their places
        EditorHost.Click(view.ItemViews[1]);
        EditorHost.Click(view.ItemViews[3], RawInputModifiers.Shift);
        await ExecuteAsync(host, view, 1, "Порядок/Обратный");
        Assert.That(GetNumbers(host), Is.EqualTo(new[] { "1", "4", "3", "2", "5", "6" }));

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False, "Every command is a single undo step");
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));
    }

    [AvaloniaTest]
    public async Task Duration_IsApplied_FromMenu()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        host.Body.AddText.Execute(null);
        host.Body[0].Model.Duration = TimeSpan.FromSeconds(3);
        await host.LayoutAsync();
        int[] getDurations() => [.. host.Body.Select(item => (int)item.Model.Duration.TotalSeconds)];

        EditorHost.Click(view.ItemViews[0]);
        await ExecuteAsync(host, view, 0, "Длительность/3 с для всех изображений вопроса");
        Assert.That(getDurations(), Is.EqualTo(new[] { 3, 3, 3, 3, 3, 3, 0 }));

        await ExecuteAsync(host, view, 0, "Длительность/3 с для всех элементов вопроса");
        Assert.That(getDurations(), Is.All.EqualTo(3));

        EditorHost.Click(view.ItemViews[2], RawInputModifiers.Shift);
        await ExecuteAsync(host, view, 0, "Длительность/Убрать (выбирает игра)");
        Assert.That(getDurations(), Is.EqualTo(new[] { 0, 0, 0, 3, 3, 3, 3 }));
        Assert.That(view.ItemViews[0].Duration!.Value, Is.EqualTo(TimeSpan.Zero), "Frames always have the field");

        EditorHost.Click(view.ItemViews[3]);
        EditorHost.Click(view.ItemViews[0], RawInputModifiers.Control);
        await ExecuteAsync(host, view, 3, "Длительность/3 с для выделенных элементов");
        Assert.That(getDurations(), Is.EqualTo(new[] { 3, 0, 0, 3, 3, 3, 3 }));

        for (var i = 0; i < 4; i++)
        {
            host.Undo();
        }

        Assert.That(getDurations(), Is.EqualTo(new[] { 3, 5, 5, 5, 5, 5, 0 }));

        // The field is opened by the command too
        EditorHost.Click(view.ItemViews[1]);
        await ExecuteAsync(host, view, 1, "Длительность/Изменить…");
        host.Type("1:30");
        host.Press(Key.Enter);
        Assert.That(host.Body[1].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(90)));
        await host.LayoutAsync();
        Assert.That(view.Summary!.Text, Is.EqualTo("7 элементов, всего ≈ 1 мин 53 с"));
    }

    [AvaloniaTest]
    public async Task SelectedItems_ArePlayedTogether()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        EditorHost.Click(view.ItemViews[1]);
        EditorHost.Click(view.ItemViews[3], RawInputModifiers.Shift);
        await ExecuteAsync(host, view, 1, "Играть одновременно");

        Assert.That(host.Body.Select(item => item.Model.WaitForFinish), Is.EqualTo(new[] { true, false, false, true, true, true }));
        Assert.That(view.ItemsPanel.Frames!.Groups.Select(group => group.Length), Is.EqualTo(new[] { 3 }));
        Assert.That(view.Summary!.Text, Is.EqualTo("6 изображений, всего 30 с"), "The game adds up times of joined pictures");
        Assert.That(PlayTimeline.Create(host.Question.Model, QuestionTypes.Simple).Steps.Where(step => step.Kind == PlayStepKind.Content).Sum(step => step.Duration.TotalSeconds), Is.EqualTo(30), "The preview shows the same time");
        await host.ScreenshotThemesAsync("editors-joined");

        await ExecuteAsync(host, view, 1, "Отсоединить от следующего");
        Assert.That(host.Body.Select(item => item.Model.WaitForFinish), Is.All.True);
        host.Undo();
        host.Undo();
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task ToolbarCommands_ProcessAllSelectedItems()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var (before, body) = (host.GetXml(), host.Body);

        // The list knows only its current item
        EditorHost.Click(view.ItemViews[1]);
        Assert.That(ContentItemsView.TryExecuteForSelection(body, body.RemoveItem), Is.False, "A single item is processed by the command itself");
        EditorHost.Click(view.ItemViews[2], RawInputModifiers.Shift);

        Assert.That(ContentItemsView.TryExecuteForSelection(body, body.AddText), Is.False, "The command does not depend on the selection");
        Assert.That(ContentItemsView.TryExecuteForSelection(body, body.MoveRight), Is.True);
        await host.LayoutAsync();
        Assert.That(GetNumbers(host), Is.EqualTo(new[] { "1", "4", "2", "3", "5", "6" }));
        ContentItemsView.TryExecuteForSelection(body, body.JoinWithNext);
        Assert.That(body.Select(item => item.Model.WaitForFinish), Is.EqualTo(new[] { true, true, false, true, true, true }));
        ContentItemsView.TryExecuteForSelection(body, body.CollapseMedia);
        await host.LayoutAsync();
        Assert.That(view.ItemViews.Select(item => item.Tile != null), Is.EqualTo(new[] { true, true, false, false, true, true }));
        ContentItemsView.TryExecuteForSelection(body, body.ExpandMedia);
        ContentItemsView.TryExecuteForSelection(body, body.RemoveItem);
        await host.LayoutAsync();
        Assert.That(GetNumbers(host), Is.EqualTo(new[] { "1", "4", "5", "6" }));

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Buttons_WorkByMouse()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        EditorHost.Click(view.ItemsPanel.Footer!);
        await host.LayoutAsync();
        await host.ScreenshotAsync("editors-add-menu");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(host.Body, Has.Count.EqualTo(7));
        Assert.That(host.Body[6].Model.Placement, Is.EqualTo(ContentPlacements.Screen));
        Assert.That(view.ItemViews[6].TextBox!.IsFocused, Is.True, "The first item of the menu adds a text");
        host.Undo();
        await host.LayoutAsync();

        // The cross appears when the pointer is over the picture
        var frame = view.ItemViews[1];
        Assert.That(frame.FindDescendant<Button>(button => button.IsVisible), Is.Null);
        host.Window.MouseMove(EditorHost.GetCenter(frame));
        await host.LayoutAsync();
        EditorHost.Click(frame.FindDescendant<Button>(button => button.IsVisible)!);
        await host.LayoutAsync();
        Assert.That(GetNumbers(host), Is.EqualTo(new[] { "1", "3", "4", "5", "6" }));
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task ContextMenu_IsOpened_ByRightButton()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        // The clicked picture is selected, but a multiple selection which contains it is kept
        EditorHost.Click(view.ItemViews[4], button: MouseButton.Right);
        await host.LayoutAsync();
        Assert.That(view.Selection.Items, Is.EqualTo(new[] { host.Body[4] }));
        await host.ScreenshotAsync("editors-menu");
        host.Press(Key.Escape);

        EditorHost.Click(view.ItemViews[0]);
        EditorHost.Click(view.ItemViews[1], RawInputModifiers.Shift);
        EditorHost.Click(view.ItemViews[1], button: MouseButton.Right);
        await host.LayoutAsync();
        Assert.That(view.Selection.Items, Has.Count.EqualTo(2));
        host.Press(Key.Escape);

        // Commands which are impossible for the selection are absent or disabled
        var menu = EditorHost.GetHeaders(ContentMenus.CreateItemMenu(view, view.ItemViews[1]));
        Assert.That(menu, Does.Not.Contain("Заменить файл…"));
        Assert.That(menu, Does.Contain("Выгрузить медиа…"));
        Assert.That(EditorHost.GetHeaders(ContentMenus.CreateAddMenu(view)), Is.EqualTo(new[] { "Добавить текст", "Добавить устный текст", "Добавить изображение", "Добавить аудио", "Добавить видео", "Добавить HTML", "Вставить" }));
    }

    [AvaloniaTest]
    public async Task File_IsShown_InSidePanel()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        EditorHost.Click(view.ItemViews[3]);
        await ExecuteAsync(host, view, 3, "Перейти к файлу");

        Assert.That(host.Document.IsSideOpened, Is.True);
        Assert.That(host.Document.Images.CurrentFile?.Name, Is.EqualTo("film01_4.jpg"));
    }

    #endregion

    #region Files

    [AvaloniaTest]
    public async Task Media_IsExported_IncludingUnsavedFiles()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var added = EditorHost.CreatePictures("новый кадр.jpg")[0];
        ContentOperations.AddFiles(host.Body, 0, [added]);
        await host.LayoutAsync();

        var folder = TestEnvironment.CreateFolder();
        host.Dialogs.SavedFile = Path.Combine(folder, "копия.jpg");
        EditorHost.Click(view.ItemViews[0]);
        await ExecuteAsync(host, view, 0, "Выгрузить медиа…");
        Assert.That(host.Dialogs.SuggestedName, Is.EqualTo("новый кадр.jpg"));
        Assert.That(File.ReadAllBytes(host.Dialogs.SavedFile), Is.EqualTo(File.ReadAllBytes(added)));

        // Several files are saved to a folder, existing ones are not overwritten
        MediaExporter.FolderSelector = _ => folder;
        File.WriteAllText(Path.Combine(folder, "film01_1.jpg"), "old");
        EditorHost.Click(view.ItemViews[2], RawInputModifiers.Shift);
        await ExecuteAsync(host, view, 0, "Выгрузить медиа…");
        Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName).Order(), Is.EqualTo(new[] { "film01_1 (1).jpg", "film01_1.jpg", "film01_2.jpg", "копия.jpg", "новый кадр.jpg" }));
        Assert.That(File.ReadAllText(Path.Combine(folder, "film01_1.jpg")), Is.EqualTo("old"));
        Assert.That(new FileInfo(Path.Combine(folder, "film01_1 (1).jpg")).Length, Is.GreaterThan(1000));

        // Errors are shown to the user
        host.Dialogs.SavedFile = Path.Combine(folder, "нет такой папки", "1.jpg");
        EditorHost.Click(view.ItemViews[4]);
        await ExecuteAsync(host, view, 4, "Выгрузить медиа…");
        Assert.That(host.App.Messages, Has.Count.EqualTo(1));
        Assert.That(host.App.Messages[0], Does.StartWith("Ошибка экспорта медиа"));
    }

    [AvaloniaTest]
    public async Task QualityControl_RefusesWrongFiles()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        host.Document.Package.HasQualityControl = true;
        var before = host.GetXml();

        // The file is bigger than one megabyte
        var path = EditorHost.CreatePictures("big.jpg")[0];
        File.WriteAllBytes(path, [.. File.ReadAllBytes(path), .. new byte[1100 * 1024]]);
        ContentOperations.AddFiles(host.Body, 1, [path]);
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.App.Messages, Has.Count.EqualTo(1));
        Assert.That(host.App.Messages[0], Does.Contain("big.jpg"));

        // Without the control the file is added, and the problem is shown near it
        host.Document.Package.HasQualityControl = false;
        ContentOperations.AddFiles(host.Body, 1, [path]);
        await host.WaitAsync(() => view.ItemViews[1].Warning != null);
        Assert.That(view.ItemViews[1].Warning, Does.Contain("превышает рекомендуемое значение"));
        Assert.That(view.ItemViews[1].IsMissing, Is.False);
    }

    [AvaloniaTest]
    public async Task RightAnswers_AreTaken_FromFileNames()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        AppSettings.Default.SetRightAnswerFromFileName = true;
        var before = host.GetXml();

        ContentOperations.AddFiles(host.Body, 1, EditorHost.CreatePictures("Титаник.jpg", $"{Guid.NewGuid()}.png"));
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "R1T1Q1", "Титаник" }), "Pasted pictures have meaningless names");

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    #endregion

    #region Pasting

    /// <summary>
    /// Copies files as Finder does it: file names are available as a text too.
    /// </summary>
    private static async Task CopyFilesAsync(EditorHost host, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            var item = new DataTransferItem();
            item.Set(DataFormat.File, (await host.Window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)))!);
            data.Add(item);
        }

        await host.Window.Clipboard!.SetDataAsync(data);
    }

    [AvaloniaTest]
    public async Task CopiedFiles_ArePasted_AfterSelectedItem()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        await CopyFilesAsync(host, EditorHost.CreatePictures("shot 10.jpg", "shot 2.jpg"));

        EditorHost.Click(view.ItemViews[2]);
        host.Press(Key.V, RawInputModifiers.Control);
        await host.WaitAsync(() => host.Body.Count == 8);
        await host.LayoutAsync();
        Assert.That(GetNumbers(host)[2..6], Is.EqualTo(new[] { "3", "shot 2", "shot 10", "4" }));
        Assert.That(host.Body[3].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(5)));
        Assert.That(view.Selection.Items, Has.Count.EqualTo(2));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task CopiedPicture_IsPasted_AsFile()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Body[0].Model.Value = "";
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        await host.Window.Clipboard!.SetBitmapAsync(new Bitmap(new MemoryStream(EditorHost.CreatePicture(1))));

        // A screenshot replaces the empty text even while the text field is focused
        EditorHost.Click(view.ItemViews[0].TextBox!);
        host.Press(Key.V, RawInputModifiers.Control);
        await host.WaitAsync(() => host.Body[0].Model.Type == ContentTypes.Image);
        Assert.That(host.Body, Has.Count.EqualTo(1));
        Assert.That(Path.GetExtension(host.Body[0].Model.Value), Is.EqualTo(".png"));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(1));
        await host.WaitAsync(() => view.ItemViews[0].Image?.Source != null);
    }

    [AvaloniaTest]
    public async Task Text_IsPasted_ToTextField()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        await host.Window.Clipboard!.SetTextAsync("Первая строка\nВторая");

        EditorHost.Click(view.ItemViews[0].TextBox!);
        view.ItemViews[0].TextBox!.SelectAll();
        host.Press(Key.V, RawInputModifiers.Control);
        await host.WaitAsync(() => view.ItemViews[0].TextBox!.Text!.StartsWith("Первая"));
        host.App.Window.FlushEditing();
        Assert.That(host.Body[0].Model.Value.ReplaceLineEndings("\n"), Is.EqualTo("Первая строка\nВторая"));

        host.Undo();
        Assert.That(host.Body[0].Model.Value, Is.EqualTo("Вопрос 1-1-1"));
    }

    [AvaloniaTest]
    public async Task CopiedItems_ArePasted_IntoAnswerOption()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        host.GetQuestion(1).SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var option = host.GetQuestion(1).AnswerOptions!.GroupValue![2].Value.ContentValue!;
        var optionView = await host.ShowAsync(new ContentItemsView(), option, host.GetQuestion(1));

        EditorHost.Click(view.ItemViews[4]);
        host.Press(Key.C, RawInputModifiers.Control);
        optionView.PasteItems();
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(option), Is.EqualTo(new[] { "film01_5.jpg" }), "An option consists of a single item");
        Assert.That(option[0].Model.Type, Is.EqualTo(ContentTypes.Image));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));
    }

    #endregion

    #region Saving

    /// <summary>
    /// Everything done with media must be in the file after saving.
    /// </summary>
    [AvaloniaTest]
    public async Task Changes_SurviveSaving()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var files = EditorHost.CreatePictures("кадр 1.jpg", "замена.jpg");
        var (addedData, replacedData) = (File.ReadAllBytes(files[0]), File.ReadAllBytes(files[1]));

        // Added, replaced, moved, copied to another question, removed
        ContentOperations.AddFiles(host.Body, 6, [files[0]]);
        ContentOperations.ReplaceFile(host.Body[1], files[1]);
        ContentOperations.Transfer([host.Body[0]], host.Body, 4, false);
        ContentOperations.Transfer([host.Body[5]], EditorHost.GetBody(host.GetQuestion(1)), 0, true);
        ContentOperations.Remove(host.Body, [host.Body[2]]);
        ContentOperations.SetDuration([host.Body[0]], TimeSpan.FromSeconds(2.5));
        ContentOperations.ToggleJoined([host.Body[0]]);
        await host.LayoutAsync();
        var (first, second) = (EditorHost.GetValues(host.Body), EditorHost.GetValues(EditorHost.GetBody(host.GetQuestion(1))));
        Assert.That(first, Is.EqualTo(new[] { "замена.jpg", "film01_3.jpg", "film01_1.jpg", "film01_5.jpg", "film01_6.jpg", "кадр 1.jpg" }));

        // The user can delete original files at once
        Directory.Delete(Path.GetDirectoryName(files[0])!, true);
        using var document = await host.SaveAndReloadAsync();
        var questions = document.Package.Rounds[0].Themes[0].Questions;
        var content = questions[0].Parameters[QuestionParameterNames.Question].ContentValue!;

        Assert.That(content.Select(item => item.Value), Is.EqualTo(first));
        Assert.That(questions[1].Parameters[QuestionParameterNames.Question].ContentValue!.Select(item => item.Value), Is.EqualTo(second));
        Assert.That(content[0].Duration, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
        Assert.That(content.Select(item => item.WaitForFinish), Is.EqualTo(new[] { false, true, true, true, true, true }));
        Assert.That(document.Images.Order(), Is.EqualTo(first.Concat(second).Distinct().Order()), "Files which are not used any more are removed from the package");
        Assert.That(Read(document, "кадр 1.jpg"), Is.EqualTo(addedData));
        Assert.That(Read(document, "замена.jpg"), Is.EqualTo(replacedData));

        // The editor shows the same pictures after saving, and everything can be still undone
        Assert.That(view.ItemViews.Any(item => item.IsMissing), Is.False);
        await host.WaitAsync(() => view.ItemViews.All(item => item.Image?.Source != null));

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(GetNumbers(host), Is.EqualTo(new[] { "1", "2", "3", "4", "5", "6" }));
        Assert.That(view.ItemViews.Any(item => item.IsMissing), Is.False);
    }

    private static byte[] Read(SIDocument document, string name)
    {
        using var source = document.Images.GetFile(name)!.Stream;
        using var target = new MemoryStream();
        source.CopyTo(target);
        return target.ToArray();
    }

    #endregion
}
