using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Editors inside tree rows.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewEditingTests
{
    private static Task<TreeHost> StartAsync() => TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 2));

    private static void Replace(TreeHost host, TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();
        host.Type(text);
    }

    [AvaloniaTest]
    public async Task Name_IsWrittenOnce_AndReverted()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        var box = host.Find<TextBox>(round, "nameBox");

        Replace(host, box, "История");
        Assert.That(round.Model.Name, Is.EqualTo("R1"), "Every letter must not be an undo step");

        await host.PressAsync(Key.Enter);
        Assert.That(round.Model.Name, Is.EqualTo("История"));
        Assert.That(host.Focused, Is.EqualTo(host.GetView(round)), "After Enter the keyboard moves between rows again");

        host.Undo();
        Assert.That(round.Model.Name, Is.EqualTo("R1"));
        Assert.That(box.Text, Is.EqualTo("R1"));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Escape_ForgetsTypedText()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        var box = host.Find<TextBox>(theme, "nameBox");

        Replace(host, box, "Ошибка");
        await host.PressAsync(Key.Escape);

        Assert.That(theme.Model.Name, Is.EqualTo("R1T1"));
        Assert.That(box.Text, Is.EqualTo("R1T1"));
        Assert.That(host.Focused, Is.EqualTo(host.GetView(theme)));
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task VisitingFields_ChangesNothing()
    {
        using var host = await StartAsync();
        host.Package.Rounds[0].Themes[0].IsExpanded = true;
        await host.LayoutAsync();

        foreach (var box in host.Panel.RealizedViews.SelectMany(view => view.GetVisualDescendants()).OfType<TextBox>().ToArray())
        {
            box.Focus();
            await host.LayoutAsync(10);
        }

        host.GetView(host.Package).Focus();
        await host.LayoutAsync();
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task TypedText_IsNotLost_WhenRowIsScrolledAway()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 6, themes: 10, questions: 2), 1000, 500);
        var round = host.Package.Rounds[0];
        var box = host.Find<TextBox>(round, "nameBox");
        Replace(host, box, "Новое имя");

        host.Panel.Offset = new Vector(0, 1500);
        await host.LayoutAsync();
        Assert.That(host.GetView(round).Bounds.Bottom, Is.LessThan(0), "The row must be outside of the viewport");
        Assert.That(host.Focused, Is.EqualTo(box));

        host.Type("!");
        Assert.That(box.Text, Is.EqualTo("Новое имя!"));

        // Another row gets the focus: the text is written, and the first row is released
        host.Find<TextBox>(host.Panel.RealizedViews.First(view => view.Row!.Node is ThemeViewModel && view.Bounds.Top > 100).Row!.Node, "nameBox").Focus();
        await host.LayoutAsync();
        Assert.That(round.Model.Name, Is.EqualTo("Новое имя!"));

        host.Panel.Offset = new Vector(0, 2000);
        await host.LayoutAsync();
        Assert.That(host.TryGetView(round), Is.Null);
    }

    [AvaloniaTest]
    public async Task TypedText_IsWritten_WhenViewIsSwitched()
    {
        using var host = await StartAsync();
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        question.IsExpanded = true;
        NodeCommands.Show(host.Document, question);
        await host.LayoutAsync();

        await host.ClickAsync(host.Find<AnswersView>(question).FindDescendant<TextBox>()!);
        host.App.Window.SelectAll();
        host.Type("Новый ответ");
        AppSettings.Default.View = ViewMode.Flat;
        await host.LayoutAsync();
        Assert.That(question.Right, Is.EqualTo(new[] { "Новый ответ" }));
    }

    [AvaloniaTest]
    public async Task TypedText_IsWritten_WhenOwnerIsCollapsed()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        Replace(host, host.Find<TextBox>(theme, "nameBox"), "Набрано");

        host.Package.Rounds[0].IsExpanded = false;
        await host.LayoutAsync();
        Assert.That(theme.Model.Name, Is.EqualTo("Набрано"));
        Assert.That(host.Package.Rounds[1].Themes.Select(item => item.Model.Name), Is.EqualTo(new[] { "R2T1", "R2T2" }), "The text must not go to another node");
    }

    [AvaloniaTest]
    public async Task PackageFields_AreWritten_AndSaved()
    {
        using var host = await StartAsync();
        var package = host.Package;
        var model = package.Model;

        Replace(host, host.Find<TextBox>(package, "nameBox"), "Мой пакет");
        Replace(host, host.Find<TextBox>(package, "dateBox"), "01.02.2026");
        Replace(host, host.Find<TextBox>(package, "restrictionBox"), "12+");
        Replace(host, host.Find<TextBox>(package, "contactBox"), "https://mysite.ru");
        Replace(host, host.Find<TextBox>(package, "PART_TextBox"), "Издатель");
        Replace(host, host.Find<NumberBox>(package, "difficultyBox"), "17");
        host.Find<OptionPicker>(package, "languagePicker").SelectedIndex = 1;
        host.GetView(package).Focus();
        await host.LayoutAsync();

        Assert.That((model.Name, model.Date, model.Restriction, model.ContactUri), Is.EqualTo(("Мой пакет", "01.02.2026", "12+", "https://mysite.ru")));
        Assert.That((model.Publisher, model.Difficulty, model.Language), Is.EqualTo(("Издатель", 10, "en-US")));

        await host.Document.Save.ExecuteAsync(null);
        using var stream = File.OpenRead(host.Document.Path);
        using var saved = SIDocument.Load(stream);
        Assert.That((saved.Package.Name, saved.Package.Publisher, saved.Package.Difficulty, saved.Package.Language), Is.EqualTo(("Мой пакет", "Издатель", 10, "en-US")));
    }

    [AvaloniaTest]
    public async Task Publisher_IsSelectedFromList_OrTyped()
    {
        using var host = await StartAsync();
        var model = host.Package.Model;
        var box = host.Find<SuggestBox>(host.Package, "publisherBox");
        host.Document.StorageContext.Publishers = ["Клуб знатоков", "Лига игры"]; // Otherwise the list is requested from the server
        await host.ClickAsync(box);
        Assert.That(box.IsDropDownOpen, Is.False);

        // The whole list is shown by the arrow
        await host.PressAsync(Key.Down);
        Assert.That(box.IsDropDownOpen, Is.True);
        await host.PressAsync(Key.Down);
        await host.PressAsync(Key.Enter);
        Assert.That((box.IsDropDownOpen, model.Publisher), Is.EqualTo((false, "Клуб знатоков")));

        // Any other text can be typed
        host.App.Window.SelectAll();
        host.Type("Новая лига");
        await host.PressAsync(Key.Enter);
        Assert.That(model.Publisher, Is.EqualTo("Новая лига"));
        Assert.That(host.Focused, Is.EqualTo(host.GetView(host.Package)));

        host.Undo();
        Assert.That((model.Publisher, box.Text), Is.EqualTo(("Клуб знатоков", "Клуб знатоков")));
        host.Undo();
        Assert.That(model.Publisher, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Publishers_AreShown_ByMouse()
    {
        using var host = await StartAsync();
        var model = host.Package.Model;
        var box = host.Find<SuggestBox>(host.Package, "publisherBox");
        host.Document.StorageContext.Publishers = ["Клуб знатоков", "Лига игры"]; // Otherwise the list is requested from the server
        box.ItemsSource = Array.Empty<string>();
        var button = box.FindDescendant<Button>(item => ToolTip.GetTip(item) is "Показать список (нужен интернет)")!;

        // The list is loaded when the field is used for the first time
        await host.ClickAsync(button);
        Assert.That(box.IsDropDownOpen, Is.False);
        box.ItemsSource = new[] { "Клуб знатоков", "Лига игры" };
        await host.LayoutAsync();
        Assert.That(box.IsDropDownOpen, Is.True);
        await host.PressAsync(Key.Down);
        await host.PressAsync(Key.Enter);
        Assert.That((box.IsDropDownOpen, model.Publisher), Is.EqualTo((false, "Клуб знатоков")));

        // All publishers are offered, although one of them is already entered
        await host.ClickAsync(button);
        await host.ScreenshotAsync("publishers");
        var list = box.GetVisualDescendants().OfType<Popup>().First().Child!.FindDescendant<ListBox>()!;
        Assert.That(list.Items, Is.EqualTo(new[] { "Клуб знатоков", "Лига игры" }));
        await host.ClickAsync(button);
        Assert.That((box.IsDropDownOpen, model.Publisher), Is.EqualTo((false, "Клуб знатоков")));
    }

    [AvaloniaTest]
    public async Task LongPublishers_DoNotCoverCaptions()
    {
        using var host = await StartAsync();
        var box = host.Find<SuggestBox>(host.Package, "publisherBox");
        host.Document.StorageContext.Publishers = ["Издательство вопросов и ответов имени Владимира Ворошилова, второй отдел"]; // Otherwise the list is requested from the server
        await host.ClickAsync(box);
        await host.PressAsync(Key.Down);

        var list = box.GetVisualDescendants().OfType<Popup>().First().Child!.FindDescendant<ListBox>()!;
        Assert.That(list.Bounds.Width, Is.GreaterThan(box.Bounds.Width));
        Assert.That(list.PointToScreen(default).X, Is.EqualTo(box.PointToScreen(default).X).Within(3));
    }

    [AvaloniaTest]
    public async Task PackageButtons_ChangePackage()
    {
        using var host = await StartAsync();
        var package = host.Package;

        host.Find<TextBox>(package, "dateBox").Focus();
        await host.ClickAsync(host.Find<Button>(package, "todayButton"));
        Assert.That(package.Model.Date, Is.EqualTo(DateTime.Now.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture)));

        await host.ClickAsync(host.Find<RepeatButton>(package, "difficultyUp"));
        Assert.That(package.Model.Difficulty, Is.EqualTo(6));
        await host.ClickAsync(host.Find<RepeatButton>(package, "difficultyDown"));
        Assert.That(package.Model.Difficulty, Is.EqualTo(5));

        // Tags are shown correctly after changes and undo
        var tags = host.Find<TextBlock>(package, "tagsText");
        Assert.That(tags.Text, Is.EqualTo("Тест"));
        package.Tags.Add("Кино");
        Assert.That(tags.Text, Is.EqualTo("Тест, Кино"));
        host.Undo();
        Assert.That(tags.Text, Is.EqualTo("Тест"));
        package.Tags.RemoveAt(0);
        Assert.That(tags.Text, Is.EqualTo("не заданы"));
    }

    [AvaloniaTest]
    public async Task QualityControl_IsUnchecked_WhenItIsRefused()
    {
        using var host = await StartAsync();
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        NodeCommands.GetBody(question)!.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, Value = "https://example.com/a.jpg" }));

        var box = host.Find<CheckBox>(host.Package, "qualityBox");
        await host.ClickAsync(box);
        Assert.That(host.Package.HasQualityControl, Is.False);
        Assert.That(box.IsChecked, Is.False);
        Assert.That(host.App.Messages, Has.Count.EqualTo(1));

        host.Undo();
        await host.ClickAsync(box);
        Assert.That(host.Package.HasQualityControl, Is.True);
        Assert.That(box.IsChecked, Is.True);
    }

    [AvaloniaTest]
    public async Task OwnRoundType_IsEntered()
    {
        using var host = await StartAsync();
        using var dialogs = new TestDialogs(App.Current!.PlatformManager);
        var round = host.Package.Rounds[0];
        host.Document.Navigate.Execute(round);
        await host.LayoutAsync();
        var picker = host.Find<OptionPicker>(round, "typePicker");

        // Cancelled
        await ChooseOwnTypeAsync();
        Assert.That((round.Model.Type, picker.SelectedItem?.ToString()), Is.EqualTo((RoundTypes.Standart, "Таблица")));

        dialogs.Text = " auction ";
        await ChooseOwnTypeAsync();
        Assert.That((round.Model.Type, picker.SelectedItem?.ToString()), Is.EqualTo(("auction", "auction")));
        host.App.Window.Undo();
        Assert.That((round.Model.Type, picker.SelectedItem?.ToString()), Is.EqualTo((RoundTypes.Standart, "Таблица")));

        // Arrow keys of the closed list do not open the window
        picker.Focus();
        await host.PressAsync(Key.Down);
        await host.PressAsync(Key.Down);
        await host.LayoutAsync();
        Assert.That(round.Model.Type, Is.EqualTo(RoundTypes.Final));

        async Task ChooseOwnTypeAsync()
        {
            await host.ClickAsync(picker);
            await host.ClickAsync(picker.ContainerFromIndex(picker.ItemCount - 1)!);
            await host.LayoutAsync();
        }
    }

    [AvaloniaTest]
    public async Task RoundType_KeepsUnknownValue()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        round.Model.Type = "custom";
        await host.LayoutAsync();

        var picker = host.Find<OptionPicker>(round, "typePicker");
        Assert.That(picker.SelectedItem!.ToString(), Is.EqualTo("custom"));
        Assert.That(round.Model.Type, Is.EqualTo("custom"));

        picker.SelectedIndex = 1;
        Assert.That(round.Model.Type, Is.EqualTo(RoundTypes.Final));
        host.Undo();
        Assert.That(round.Model.Type, Is.EqualTo("custom"));
    }

    [AvaloniaTest]
    public async Task ThemeBadge_ShowsFilledQuestions()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        var badge = host.Find<TextBlock>(theme, "badgeText");
        Assert.That(badge.Text, Is.EqualTo("✓ 2"));

        theme.Questions[0].Right[0] = "";
        await host.App.WaitAsync(() => badge.Text != "✓ 2", 3000);
        Assert.That(badge.Text, Is.EqualTo("вопросы 2/2  ·  ответы 1/2"));

        theme.Questions.RemoveAt(0);
        theme.Questions.RemoveAt(0);
        Assert.That(badge.IsEffectivelyVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task Price_IsEdited_AndEmptyQuestionHasNoPrice()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();
        var question = theme.Questions[0];
        var box = host.Find<NumberBox>(question, "priceBox");

        Replace(host, box, "250");
        await host.PressAsync(Key.Enter);
        Assert.That(question.Model.Price, Is.EqualTo(250));
        Assert.That(host.Focused, Is.EqualTo(host.GetView(question)));

        Replace(host, box, "999");
        await host.PressAsync(Key.Escape);
        Assert.That((question.Model.Price, box.Text), Is.EqualTo((250, "250")), "The typed text is forgotten");
        Assert.That(host.Focused, Is.EqualTo(host.GetView(question)));

        // As in the original: text instead of the price, the price cannot be changed
        question.SwitchEmpty.Execute(null);
        await host.LayoutAsync();
        Assert.That(box.IsEffectivelyVisible, Is.False);
        Assert.That(host.Find<TextBlock>(question, "emptyText").Text, Is.EqualTo("(пустой)"));

        host.Undo();
        await host.LayoutAsync();
        Assert.That(box.IsEffectivelyVisible, Is.True);
        Assert.That(box.Text, Is.EqualTo("250"));
    }

    [AvaloniaTest]
    public async Task NewRoundAndTheme_AreReadyForTyping()
    {
        using var host = await StartAsync();
        await host.SelectAsync(host.Package);

        host.Package.AddRound.Execute(null);
        await host.LayoutAsync();
        var round = host.Package.Rounds[2];
        Assert.That(host.Focused, Is.EqualTo(host.Find<TextBox>(round, "nameBox")));
        host.Type("Финал");
        await host.PressAsync(Key.Enter);
        Assert.That(round.Model.Name, Is.EqualTo("Финал"), "The default name is selected, so typing replaces it");

        // Cmd+Enter adds a nested node
        await host.PressAsync(Key.Enter, RawInputModifiers.Control);
        Assert.That(round.Themes, Has.Count.EqualTo(1));
        Assert.That(round.IsExpanded, Is.True);
        Assert.That(host.Focused, Is.EqualTo(host.Find<TextBox>(round.Themes[0], "nameBox")));
        Assert.That(QDocument.ActivatedObject, Is.Null);
    }

    [AvaloniaTest]
    public async Task NewQuestion_IsExpanded_AndGetsFocus()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        await host.SelectAsync(theme);

        theme.AddQuestion.Execute(null);
        var question = theme.Questions[2];
        await host.App.WaitAsync(() => host.TryGetView(question)?.IsKeyboardFocusWithin == true);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(question));
        Assert.That(question.IsExpanded, Is.True, "A collapsed question has no editors");
        Assert.That(QDocument.ActivatedObject, Is.Null, "A forgotten object would steal the focus later");

        // Commands of the toolbar add parts to a collapsed question
        question.IsExpanded = false;
        await host.LayoutAsync();
        question.AddComments.Execute(null);
        Assert.That(QDocument.ActivatedObject, Is.Not.Null);
        await host.App.WaitAsync(() => QDocument.ActivatedObject == null);
        Assert.That(question.IsExpanded, Is.True);
    }

    [AvaloniaTest]
    public async Task Statistics_AreShown_WhenEnabled()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        theme.Questions[0].TriesPercent = 40;
        theme.Questions[0].RightPercent = 75;
        await host.LayoutAsync();
        var view = host.GetView(theme.Questions[0]);
        bool isShown() => view.FindDescendant<StackPanel>(panel => panel.Name == "statistics")!.IsEffectivelyVisible;

        Assert.That(isShown(), Is.False);
        host.Document.ShowQuestionStatistics = true;
        await host.LayoutAsync();
        Assert.That(isShown(), Is.True);
        Assert.That(view.FindDescendant<TextBlock>(text => text.Text == "75%"), Is.Not.Null);
        host.App.Messages.Clear(); // There is no network in tests
    }
}
