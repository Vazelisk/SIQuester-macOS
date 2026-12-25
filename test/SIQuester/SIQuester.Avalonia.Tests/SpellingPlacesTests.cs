using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Replace;
using SIQuester.Mac.Views.Spelling;
using SIQuester.Mac.Views.Tree;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Fields which are checked: texts in a natural language. Numbers, links, names of people and files, templates, search fields are not checked.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingPlacesTests
{
    /// <summary>
    /// Creates a package in which every text describes its field.
    /// </summary>
    private static string CreatePackage()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "places.siq");
        using var stream = File.Create(path);
        using var document = SIDocument.Create("Имя пакета", "Автор пакета", stream);
        var package = document.Package;
        (package.Date, package.Publisher, package.Restriction, package.ContactUri) = ("Дата", "Издатель", "Ограничение", "Контакты");
        AddInfo(package, "пакета");

        var round = new Round { Name = "Имя раунда" };
        var theme = new Theme { Name = "Имя темы" };
        var secret = TestPackages.CreateQuestion(100, "Текст вопроса", "Ответ");
        secret.Wrong.Add("Неправильный ответ");
        secret.TypeName = QuestionTypes.Secret;
        secret.Parameters[QuestionParameterNames.Theme] = new StepParameter { Type = StepParameterTypes.Simple, SimpleValue = "Тема секрета" };
        secret.Parameters[QuestionParameterNames.Answer] = CreateContent("Сложный ответ");
        AddInfo(secret, "вопроса");

        var select = TestPackages.CreateQuestion(200, "Вопрос с вариантами", "A");
        select.Parameters[QuestionParameterNames.AnswerType] = new StepParameter { Type = StepParameterTypes.Simple, SimpleValue = StepParameterValues.SetAnswerTypeType_Select };

        select.Parameters[QuestionParameterNames.AnswerOptions] = new StepParameter
        {
            Type = StepParameterTypes.Group,
            GroupValue = new StepParameters { ["A"] = CreateContent("Первый вариант"), ["B"] = CreateContent("Второй вариант") }
        };

        theme.Questions.AddRange([secret, select]);
        round.Themes.Add(theme);
        package.Rounds.Add(round);
        document.Save();
        return path;

        static StepParameter CreateContent(string text) =>
            new() { Type = StepParameterTypes.Content, ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = text }] };

        static void AddInfo(InfoOwner owner, string name)
        {
            owner.Info.Sources.Add($"Источник {name}");
            owner.Info.Comments.Text = $"Комментарий {name}";
            owner.Info.ShowmanComments = new Comments { Text = $"Комментарий ведущему {name}" };
        }
    }

    /// <summary>
    /// Gets visible fields which are checked.
    /// </summary>
    private static string[] GetFields(Visual page, SpellingKind kind) =>
        [.. page.GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible && SpellCheck.GetKind(box) == kind).Select(box => box.Text ?? "")];

    [AvaloniaTest]
    public async Task Tree()
    {
        using var host = await TreeHost.StartAsync(CreatePackage(), 1500, 1500);
        NodeCommands.SetExpanded(host.Package, true, true);
        await host.LayoutAsync(300);

        Assert.That(GetFields(host.View, SpellingKind.Title), Is.EquivalentTo(new[]
        {
            "Имя пакета", "Имя раунда", "Имя темы", "Тема секрета", "Ответ", "Неправильный ответ", "Первый вариант", "Второй вариант"
        }));

        Assert.That(GetFields(host.View, SpellingKind.Text), Is.EquivalentTo(new[]
        {
            "Комментарий пакета", "Комментарий ведущему пакета", "Текст вопроса", "Сложный ответ", "Комментарий вопроса", "Комментарий ведущему вопроса", "Вопрос с вариантами"
        }));

        Assert.That(GetFields(host.View, SpellingKind.None), Is.SupersetOf(new[]
        {
            "Дата", "Издатель", "Ограничение", "Контакты", "Автор пакета", "Источник пакета", "Источник вопроса", "5", "100", "200"
        }));
    }

    [AvaloniaTest]
    public async Task TilesPanel()
    {
        using var host = await FlatHost.StartAsync(CreatePackage(), edit: EditMode.FixedPanel, height: 1500);

        await host.ClickAsync(host.Package);
        Assert.That(GetFields(host.Panel, SpellingKind.Title), Is.EqualTo(new[] { "Имя пакета" }));
        Assert.That(GetFields(host.Panel, SpellingKind.Text), Is.EqualTo(new[] { "Комментарий пакета", "Комментарий ведущему пакета" }));

        await host.ClickAsync(host.Package.Rounds[0]);
        Assert.That(GetFields(host.Panel, SpellingKind.Title), Is.EqualTo(new[] { "Имя раунда" }));

        await host.ClickAsync(host.Question(0, 0, 0));
        Assert.That(GetFields(host.Panel, SpellingKind.Title), Is.EquivalentTo(new[] { "Тема секрета", "Ответ", "Неправильный ответ" }));
        Assert.That(GetFields(host.Panel, SpellingKind.Text), Is.EquivalentTo(new[] { "Текст вопроса", "Сложный ответ", "Комментарий вопроса", "Комментарий ведущему вопроса" }));
    }

    [AvaloniaTest]
    public async Task Pages()
    {
        using var host = await AppHost.StartAsync();

        host.Main.SetSettings.Execute(null);
        var settings = await host.WaitForPageAsync<SettingsView>();
        AppSettings.Default.UseGPT = true;
        await host.LayoutAsync();
        Assert.That(GetNames(settings), Is.Empty);

        host.Main.New.Execute(null);
        Assert.That(GetNames(await host.WaitForPageAsync<NewView>()), Is.EqualTo(new[] { "nameBox" }));

        host.Main.SearchFolder.Execute(null);
        Assert.That(GetNames(await host.WaitForPageAsync<SearchFolderView>()), Is.Empty);

        host.Main.ImportTxt.Execute(null);
        Assert.That(GetNames(await host.WaitForPageAsync<ImportTextView>()), Is.EqualTo(new[] { "textBox" }));
    }

    [AvaloniaTest]
    public async Task ImportedFragment()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(ImportTextPage.TextWithProblems);
        Assert.That(GetNames(page.View), Is.EqualTo(new[] { "fragmentBox" }), "Templates of the import are not texts");
    }

    [AvaloniaTest]
    public async Task Wizard()
    {
        using var host = await AppHost.StartAsync();
        var (_, view) = await host.OpenMediaWizardAsync();
        await host.LayoutAsync();
        Assert.That(GetNames(view), Is.SupersetOf(new[] { "answers", "questionText", "packageName" }));
        Assert.That(view.GetVisualDescendants().OfType<TextBox>().Where(box => box.Name == "themesPerRound").All(box => SpellCheck.GetKind(box) == SpellingKind.None), Is.True);
    }

    [AvaloniaTest]
    public async Task Tools()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        PackageTools.OpenReplace(host.Document);
        await host.LayoutAsync();
        var replace = host.Window.OwnedWindows.OfType<ReplaceWindow>().Single();
        Assert.That(GetNames(replace), Is.Empty);
        replace.Close();

        PackageTools.OpenBulkEdit(host.Document);
        await host.LayoutAsync();
        var bulk = host.Window.OwnedWindows.OfType<BulkEditWindow>().Single();
        var options = ((BulkEditViewModel)bulk.DataContext!).Options;

        foreach (var (field, isChecked) in options.InfoFields.Zip([false, false, true, true]))
        {
            field.IsEnabled = true;
            await host.LayoutAsync();
            var box = bulk.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsEffectivelyVisible && box.DataContext == field);
            Assert.That(SpellCheck.GetKind(box) == SpellingKind.Text, Is.EqualTo(isChecked), field.Title);
            field.IsEnabled = false;
        }

        Assert.That(GetNames(bulk), Is.Empty, "Other fields are filters, templates and numbers");
    }

    [AvaloniaTest]
    public async Task FramesOfFilms()
    {
        using var host = await FrameGrabberHost.StartAsync();
        Assert.That(host.Window.GetVisualDescendants().OfType<TextBox>().Where(box => SpellCheck.GetKind(box) != SpellingKind.None).Select(box => box.Name), Is.EqualTo(new[] { "answers" }));
    }

    /// <summary>
    /// Names of visible fields which are checked.
    /// </summary>
    private static string?[] GetNames(Visual page) =>
        [.. page.GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible && SpellCheck.GetKind(box) != SpellingKind.None).Select(box => box.Name)];
}
