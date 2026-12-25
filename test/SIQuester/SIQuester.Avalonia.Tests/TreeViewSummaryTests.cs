using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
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
/// Short form of questions.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewSummaryTests
{
    /// <summary>
    /// Opens a package with a single expanded theme.
    /// </summary>
    private static async Task<(TreeHost Host, ThemeViewModel Theme)> StartAsync(string? package = null)
    {
        var host = await TreeHost.StartAsync(package ?? TestPackages.CreateSimple());
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();
        return (host, theme);
    }

    private static T[] FindAll<T>(TreeHost host, IItemViewModel node) => [.. host.GetView(node).GetVisualDescendants().OfType<T>()];

    private static string[] GetTexts(TreeHost host, IItemViewModel node) =>
        [.. host.GetView(node).FindDescendant<QuestionSummaryView>()!.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text!)];

    [AvaloniaTest]
    public async Task Summary_DescribesAllQuestionTypes()
    {
        using var host = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var themes = host.Package.Rounds[0].Themes;

        QuestionSummary get(int theme, int question) => QuestionSummary.Create(themes[theme].Questions[question]);

        var usual = get(0, 0);
        Assert.That((usual.TypeName, usual.Answer), Is.EqualTo(("", "А это правильный ответ")));
        Assert.That(usual.Content.Select(item => (item.Type, item.Text)), Is.EqualTo(new[] { (ContentTypes.Text, "Это текст вопроса") }));
        Assert.That(usual.Info, Does.StartWith("Комментарии: Это комментарий к вопросу"));

        Assert.That(get(0, 1).AnswerDetails, Does.Contain("Неправильные ответы: Неправильная версия"));

        var secret = get(0, 4);
        Assert.That(secret.TypeName, Is.EqualTo("С секретом"));
        Assert.That(secret.TypeDetails, Does.Contain("Тема: Новая тема").And.Contain("Стоимость: от 100 до 1000 с шагом 200").And.Contain("Режим передачи: Кому угодно"));

        Assert.That((get(0, 6).IsContentMissing, get(0, 6).IsAnswerMissing), Is.EqualTo((false, false)), "This type has no content");
        Assert.That((get(0, 8).IsContentMissing, get(0, 8).IsAnswerMissing), Is.EqualTo((false, false)), "The question is empty on purpose");
        Assert.That(get(0, 9).TypeName, Is.EqualTo("custom"));

        var oral = get(1, 1).Content;
        Assert.That(oral.Select(item => (item.IsOral, item.Duration.TotalSeconds)), Is.EqualTo(new[] { (true, 0d), (false, 8d) }));
        Assert.That(get(1, 5).Content.Select(item => item.IsJoined), Is.EqualTo(new[] { true, false }), "The text is shown together with the sound");
        Assert.That(get(1, 7).AnswerContent.Single().Type, Is.EqualTo(ContentTypes.Image));

        Assert.That(get(2, 0).Answer, Is.EqualTo("C. Вариант 3"));
        Assert.That(get(2, 0).AnswerDetails, Does.Contain("✓ C. Вариант 3").And.Contain("D. Вариант 4"));
        Assert.That(get(2, 1).Answer, Is.EqualTo("100 ± 5"));
        Assert.That(get(2, 2).Answer, Is.EqualTo("Точка (0,46; 0,7)"));
        Assert.That(get(2, 3).AnswerDuration, Is.EqualTo(15));
        Assert.That(get(3, 2).Answer, Is.EqualTo("Мини-игра (HTML)"));
    }

    [AvaloniaTest]
    public async Task Summary_FollowsChanges()
    {
        var (host, theme) = await StartAsync();
        using var _ = host;
        var question = theme.Questions[0];
        Assert.That(GetTexts(host, question), Is.EqualTo(new[] { "Вопрос 1-1-1", "R1T1Q1" }));

        question.TypeName = QuestionTypes.Stake;
        NodeCommands.GetBody(question)![0].Model.Value = "Первая строка\r\n  вторая   строка";
        question.Right.Add("второй");
        question.Info.Comments.Text = "Пояснение";
        await host.LayoutAsync();
        Assert.That(GetTexts(host, question), Is.EqualTo(new[] { "Со ставкой", "Первая строка вторая строка", "R1T1Q1, второй" }));

        // Unfinished questions are visible at once
        question.Right.RemoveAt(1);
        question.Right[0] = "";
        NodeCommands.GetBody(question)![0].Model.Value = " ";
        await host.LayoutAsync();
        Assert.That(GetTexts(host, question), Is.EqualTo(new[] { "Со ставкой", "нет содержимого", "нет ответа" }));

        for (var i = 0; i < 7; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(GetTexts(host, question), Is.EqualTo(new[] { "Вопрос 1-1-1", "R1T1Q1" }));
    }

    [AvaloniaTest]
    public async Task Pictures_FollowTheirFiles()
    {
        var (host, theme) = await StartAsync();
        using var _ = host;
        var question = theme.Questions[0];
        var folder = TestEnvironment.CreateFolder();
        var image = host.Document.Images.AddFile(TestPictures.Create(Path.Combine(folder, "a.png"), 60, 40));
        var body = NodeCommands.GetBody(question)!;
        body.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "a.png" }));
        body.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "missing.png" }));
        body.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Audio, IsRef = true, Value = "missing.mp3" }));

        MediaImage picture(int index) => FindAll<MediaImage>(host, question)[index];
        int warnings() => FindAll<Icon>(host, question).Count(icon => icon.Classes.Contains("summaryWarning"));

        await host.App.WaitAsync(() => FindAll<MediaImage>(host, question).Length == 2 && picture(0).Source?.Size.Width == 60 && warnings() == 1);
        Assert.That(FindAll<Button>(host, question).Any(button => button.Classes.Contains("summaryFile")), Is.False, "A missing file cannot be played");
        Assert.That(GetTexts(host, question), Does.Contain("missing.mp3"));
        Assert.That(host.App.Messages, Is.Empty, "A message for every missing file would make the package unusable");
        await host.ScreenshotAsync("missing-files");

        // The missing file is added, the existing one is replaced, for example by a smaller one
        host.Document.Images.AddFile(TestPictures.Create(Path.Combine(folder, "missing.png"), 50, 30));
        await host.App.WaitAsync(() => picture(1).Source?.Size.Width == 50 && warnings() == 0);
        host.Document.Images.ReplaceFile(image, TestPictures.Create(Path.Combine(folder, "b.png"), 30, 20));
        await host.App.WaitAsync(() => picture(0).Source?.Size.Width == 30);
    }

    [AvaloniaTest]
    public async Task Answers_AreAlignedBySetting()
    {
        var (host, theme) = await StartAsync();
        using var _ = host;
        var view = host.GetView(theme.Questions[0]);

        double getLeft() => view.FindDescendant<TextBlock>(block => block.Text == "R1T1Q1")!.TranslatePoint(default, view)!.Value.X;

        Assert.That(getLeft(), Is.GreaterThan(view.Bounds.Width - 150));
        AppSettings.Default.AlightAnswersRight = false;
        await host.LayoutAsync();
        Assert.That(getLeft(), Is.LessThan(400));
    }

    [AvaloniaTest]
    public async Task DoubleClick_StartsEditingOfClickedPart()
    {
        var (host, theme) = await StartAsync(FramePackages.Create(themes: 1, questions: 2, frames: 4));
        using var _ = host;
        var question = theme.Questions[0];
        question.TypeName = QuestionTypes.ForAll;
        await host.LayoutAsync();

        async Task<Control> doubleClickAsync(Func<Visual> find)
        {
            question.IsExpanded = false;
            await host.LayoutAsync();
            await host.DoubleClickAsync(host.GetPoint(find()));
            Assert.That(question.IsExpanded, Is.True);
            return (Control)host.Focused!;
        }

        var frame = await doubleClickAsync(() => FindAll<SummaryFrame>(host, question)[2]);
        Assert.That(frame.FindAncestor<ContentItemView>()?.Item, Is.EqualTo(NodeCommands.GetBody(question)![2]));

        var answer = await doubleClickAsync(() => FindAll<TextBlock>(host, question).First(block => block.Text == "Фильм 1-1"));
        Assert.That((answer as TextBox)?.Text, Is.EqualTo("Фильм 1-1"));

        var type = await doubleClickAsync(() => FindAll<TextBlock>(host, question).First(block => block.Text == "Для всех"));
        Assert.That((type as OptionPicker)?.Value, Is.EqualTo(QuestionTypes.ForAll));

        var first = await doubleClickAsync(() => host.Find<TreeGrip>(question));
        Assert.That(first.FindAncestor<ContentItemView>()?.Item, Is.EqualTo(NodeCommands.GetBody(question)![0]), "The content is edited by default");
    }

    [AvaloniaTest]
    public async Task ExpandedQuestion_HasEditors_AndEmptyQuestionCanBeFilled()
    {
        var (host, theme) = await StartAsync();
        using var _ = host;
        var question = theme.Questions[0];
        question.IsExpanded = true;
        await host.LayoutAsync();
        var view = host.GetView(question);

        Assert.That(view.FindDescendant<QuestionParametersView>()?.DataContext, Is.EqualTo(question));
        Assert.That(view.FindDescendant<AnswersView>()?.DataContext, Is.EqualTo(question));
        Assert.That(view.FindDescendant<QuestionSummaryView>(), Is.Null);

        question.SwitchEmpty.Execute(null);
        await host.LayoutAsync();
        Assert.That(FindAll<TextBox>(host, question).Any(box => box.IsEffectivelyVisible), Is.False, "There is nothing to edit");
        await host.ClickAsync(FindAll<TextBlock>(host, question).First(block => block.Text == "Сделать непустым"));
        Assert.That(question.Model.Price, Is.EqualTo(100));

        question.IsExpanded = false;
        await host.LayoutAsync();
        Assert.That(view.FindDescendant<QuestionParametersView>(), Is.Null, "Hidden editors must not take memory and time");
    }
}
