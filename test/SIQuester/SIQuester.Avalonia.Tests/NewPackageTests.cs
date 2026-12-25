using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Mac.Views.Workspaces.NewPackage;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Page which creates packages.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class NewPackageTests
{
    private const string FramesPreset = "Угадай по кадрам: 4 раунда";
    private const string SinglePreset = "Один раунд";
    private const string CustomPackage = "Нестандартный пакет";

    private static async Task<(NewView view, NewPackageModel model)> OpenAsync(AppHost host)
    {
        host.Main.New.Execute(null);
        var view = await host.WaitForPageAsync<NewView>();
        return (view, (NewPackageModel)view.Get<DockPanel>("root").DataContext!);
    }

    private static void Select(NewPackageModel model, string title)
    {
        model.Selected = model.Starts.First(start => start.Title == title);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Describes a package: round types and themes with prices of questions.
    /// </summary>
    private static string[] Describe(Package package) =>
    [
        .. package.Rounds.Select(round =>
            $"{round.Name} {round.Type} {round.Themes.Count}: {string.Join(" ", round.Themes.Select(theme => string.Join(",", theme.Questions.Select(question => question.Price))).Distinct())}")
    ];

    [AvaloniaTest]
    public async Task Enter_CreatesClassicPackage()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host);

        Assert.That(model.Rounds.Select(round => round.Prices).Take(3), Is.EqualTo(new[] { "100, 200, 300, 400, 500", "200, 400, 600, 800, 1000", "300, 600, 900, 1200, 1500" }), "Prices are shown before creation");
        Assert.That(model.Summary, Is.EqualTo("4 раунда, 25 тем, 97 вопросов"));
        await host.ScreenshotAsync("new-classic");

        host.Type(view.Get<TextBox>("nameBox"), "Мой пакет");
        host.Type(view.Get<TextBox>("authorBox"), "Автор вопросов");
        host.Press(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        var package = host.Document.Document.Package;

        Assert.That(Describe(package), Is.EqualTo(new[]
        {
            "1 standart 6: 100,200,300,400,500",
            "2 standart 6: 200,400,600,800,1000",
            "3 standart 6: 300,600,900,1200,1500",
            "ФИНАЛ final 7: 0"
        }));

        Assert.That(package.Name, Is.EqualTo("Мой пакет"));
        Assert.That(package.Info.Authors, Is.EqualTo(new[] { "Автор вопросов" }));
        Assert.That(package.HasQualityControl, Is.True);
        Assert.That(package.Language, Is.EqualTo("ru-RU"));
        Assert.That(package.Date, Is.EqualTo(DateTime.Now.ToString("dd.MM.yyyy")));
        Assert.That(Guid.TryParse(package.ID, out _), Is.True);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(1), "The wizard is replaced with the document");

        var question = package.Rounds[0].Themes[0].Questions[0];
        Assert.That(question.Parameters[QuestionParameterNames.Question].ContentValue, Has.Count.EqualTo(1));
        Assert.That(question.Right, Is.EqualTo(new[] { "" }));
    }

    [AvaloniaTest]
    public async Task FramesPreset_CreatesDifferentThemeCounts()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host);

        Select(model, FramesPreset);
        Assert.That(model.Rounds.Select(round => round.Prices), Is.EqualTo(new[] { "100, 200, 300, 400", "200, 400, 600, 800", "300, 600, 900, 1200", "400, 800, 1200, 1600" }));
        Assert.That(model.Summary, Is.EqualTo("4 раунда, 22 темы, 88 вопросов"));
        await host.ScreenshotAsync("new-frames");

        view.Get<CheckBox>("qualityBox").IsChecked = false;
        view.Get<Button>("createButton").Focus();
        host.Press(Key.Space);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        Assert.That(Describe(host.Document.Document.Package), Is.EqualTo(new[]
        {
            "1-й раунд standart 6: 100,200,300,400",
            "2-й раунд standart 6: 200,400,600,800",
            "3-й раунд standart 5: 300,600,900,1200",
            "4-й раунд standart 5: 400,800,1200,1600"
        }));

        Assert.That(
            host.Document.Document.Package.Rounds.SelectMany(round => round.Themes).Select(theme => theme.Name),
            Is.EqualTo(Enumerable.Range(1, 22).Select(number => $"Тема {number}")),
            "Themes are named like in the wizard: a player cannot select a theme without a name");

        Assert.That(host.Document.Document.Package.HasQualityControl, Is.False);
        Assert.That(AppSettings.Default.UseQualityControl, Is.False, "The choice is remembered");
        Assert.That(AppSettings.Default.HasChanges, Is.True, "The choice must be saved");
    }

    [AvaloniaTest]
    public async Task CustomParameters_AreTypedAndApplied()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host);

        Select(model, SinglePreset);
        Assert.That(model.Rounds, Has.Count.EqualTo(1));

        host.Type(view.Get<TextBox>("roundBox"), "2");
        host.Press(Key.Enter);
        Assert.That(host.Main.ActiveDocument, Is.Null, "The first Enter only applies the number");
        Assert.That(model.Selected.Title, Is.EqualTo(CustomPackage), "Changed parameters are not a ready set");
        Assert.That(model.Rounds.Select(round => round.ThemeCount), Is.EqualTo(new[] { 6, 6 }));

        host.Type(view.Get<TextBox>("themeBox"), "3");
        host.Type(view.Get<TextBox>("questionBox"), "2");
        host.Type(view.Get<TextBox>("priceBox"), "50");
        view.Get<CheckBox>("finalBox").IsChecked = true;
        host.Type(view.Get<TextBox>("finalThemeBox"), "4");

        // The number of themes can be changed in one round
        var roundField = view.Get<ItemsControl>("rounds").FindDescendant<NumberBox>(box => box is { IsVisible: true, DataContext: RoundRow { Name: "2" } })!;
        roundField.Focus();
        roundField.SelectAll();
        host.Window.KeyTextInput("1");
        host.Press(Key.Enter);
        Assert.That(model.Rounds.Select(round => round.ThemeCount), Is.EqualTo(new[] { 3, 1, 4 }));
        Assert.That(roundField.IsKeyboardFocusWithin, Is.True, "Editing must not be interrupted");
        await host.ScreenshotAsync("new-custom");

        host.Press(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        Assert.That(Describe(host.Document.Document.Package), Is.EqualTo(new[]
        {
            "1 standart 3: 50,100",
            "2 standart 1: 100,200",
            "ФИНАЛ final 4: 0"
        }));
    }

    [AvaloniaTest]
    public async Task TooLargePackage_IsNotCreated()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host);

        host.Type(view.Get<TextBox>("roundBox"), "500");
        host.Press(Key.Enter);
        Assert.That(model.RoundCount, Is.EqualTo(NewPackageModel.MaximumRoundCount));

        host.Type(view.Get<TextBox>("themeBox"), "50");
        host.Press(Key.Enter);
        Assert.That(model.IsTooLarge, Is.True);
        Assert.That(view.Get<Button>("createButton").IsEnabled, Is.False);

        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(host.Main.ActiveDocument, Is.Null);
    }

    [AvaloniaTest]
    public async Task StandardTemplates_AreCreatedByOriginalWizard()
    {
        using var host = await AppHost.StartAsync();

        var (_, model) = await OpenAsync(host);
        Select(model, "Коллекция тем");
        Assert.That(model.Summary, Is.EqualTo("1 раунд, 0 тем, 0 вопросов"));
        model.Create();
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(Describe(host.Document.Document.Package), Is.EqualTo(new[] { "Коллекция тем standart 0: " }));

        (_, model) = await OpenAsync(host);
        Select(model, "Пустой пакет");
        Assert.That(model.HasRounds, Is.False);
        model.Create();
        await host.WaitAsync(() => host.Main.DocList.Count == 2 && host.Document.Package.Rounds.Count == 0);

        (_, model) = await OpenAsync(host);
        Select(model, "Демонстрационный пакет");
        await host.WaitAsync(() => model.HasRounds);
        Assert.That(model.Summary, Is.EqualTo("2 раунда, 7 тем, 35 вопросов"));
        Assert.That(model.HasQualityControl, Is.False, "The flag of the template is used");
        await host.ScreenshotAsync("new-demo");
        model.Create();
        await host.WaitAsync(() => host.Document.QuestionCount == 35);
    }

    [AvaloniaTest]
    public async Task OwnTemplate_IsUsedAndRemoved()
    {
        using var host = await AppHost.StartAsync();

        // The same way is used by the "Save as template" command
        var folder = IPackageTemplatesRepository.TemplateFolder;
        Directory.CreateDirectory(folder);
        File.Copy(TestPackages.CreateSimple(2, 3, 4), Path.Combine(folder, "own1.siq"), true);
        File.Copy(TestPackages.CreateSimple(), Path.Combine(folder, "own2.siq"), true);
        var repository = SIQuester.Mac.App.Current!.Services.GetRequiredService<IPackageTemplatesRepository>();
        repository.AddTemplate(new PackageTemplate { Name = "Кино", FileName = "own1.siq" });
        repository.AddTemplate(new PackageTemplate { Name = "Музыка", FileName = "own2.siq" });

        try
        {
            var (view, model) = await OpenAsync(host);
            Select(model, "Кино");
            await host.WaitAsync(() => model.HasRounds);
            Assert.That(model.Summary, Is.EqualTo("2 раунда, 6 тем, 24 вопроса"));
            Assert.That(model.Rounds[1].Prices, Is.EqualTo("200, 400, 600, 800"));
            await host.ScreenshotAsync("new-own");

            host.Type(view.Get<TextBox>("nameBox"), "Копия");
            host.Press(Key.Enter);
            await host.WaitAsync(() => host.Main.ActiveDocument != null);
            var package = host.Document.Document.Package;
            Assert.That(package.Name, Is.EqualTo("Копия"));
            Assert.That(package.Rounds[1].Themes[2].Questions[3].Right[0], Is.EqualTo("R2T3Q4"));
            Assert.That(host.Document.Path, Is.Empty, "The template file must not be overwritten");

            // An opened document reads media from the template, and Windows does not allow to delete an opened file
            var document = host.Document;
            document.Dispose();
            host.Main.DocList.Remove(document);

            (view, model) = await OpenAsync(host);
            Select(model, "Кино");
            host.Answer = (_, buttons) => buttons[0].Result; // "No"
            view.Get<Button>("removeButton").PerformClick();
            Assert.That(model.Selected.Title, Is.EqualTo("Кино"));
            Assert.That(File.Exists(Path.Combine(folder, "own1.siq")), Is.True);

            host.Answer = null;
            view.Get<ListBox>("starts").ContainerFromItem(model.Selected)!.Focus();
            host.Press(Key.Delete);
            Assert.That(host.Messages[^1], Does.Contain("Кино"));
            Assert.That(File.Exists(Path.Combine(folder, "own1.siq")), Is.False);
            Assert.That(model.Selected.Title, Is.EqualTo("Музыка"));
            Assert.That(model.Selected.Group, Is.EqualTo("Мои шаблоны"), "The caption belongs to the first template of the group");
            Assert.That(model.Source.CurrentTemplate.Name, Is.EqualTo("Музыка"));
            Assert.That(new SIQuester.ViewModel.Services.PackageTemplatesRepository().Templates.Select(template => template.Name), Is.EqualTo(new[] { "Музыка" }));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [AvaloniaTest]
    public async Task BrokenTemplate_ShowsError()
    {
        using var host = await AppHost.StartAsync();
        var repository = SIQuester.Mac.App.Current!.Services.GetRequiredService<IPackageTemplatesRepository>();
        repository.AddTemplate(new PackageTemplate { Name = "Потерянный", FileName = "missing.siq" });

        try
        {
            var (view, model) = await OpenAsync(host);
            Select(model, "Потерянный");
            await host.WaitAsync(() => model.OutlineError != null);
            Assert.That(view.Get<Button>("createButton").IsEnabled, Is.False);

            Select(model, FramesPreset);
            Assert.That(model.OutlineError, Is.Null);
            Assert.That(model.CanCreate, Is.True);
        }
        finally
        {
            Directory.Delete(IPackageTemplatesRepository.TemplateFolder, true);
        }
    }

    [AvaloniaTest]
    public async Task EmptyName_IsReplacedWithDefault_AndDoubleClickCreates()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host);

        var box = view.Get<TextBox>("nameBox");
        box.Focus();
        box.Clear();
        Dispatcher.UIThread.RunJobs();

        var item = view.Get<ListBox>("starts").ContainerFromIndex(2)!;
        var point = item.TranslatePoint(new Point(60, 15), host.Window)!.Value;

        for (var i = 0; i < 2; i++)
        {
            host.Window.MouseDown(point, MouseButton.Left);
            host.Window.MouseUp(point, MouseButton.Left);
        }

        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(host.Document.Document.Package.Name, Is.EqualTo(model.DefaultName));
        Assert.That(host.Document.Package.Rounds, Has.Count.EqualTo(1));
    }
}
