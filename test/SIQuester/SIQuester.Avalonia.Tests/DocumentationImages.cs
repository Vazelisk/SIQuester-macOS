using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Creates screenshots for the documentation. They are saved to the folder set by the SIQ_SHOTS environment variable, without it nothing is done.
/// </summary>
internal sealed class DocumentationImages
{
    private static readonly (string Theme, string[] Answers)[] Themes =
    [
        ("Горы", ["Эльбрус", "Монблан", "Килиманджаро", "Фудзияма"]),
        ("Острова", ["Исландия", "Мадагаскар", "Мальта", "Шри-Ланка"]),
        ("Пустыни", ["Сахара", "Гоби", "Атакама", "Намиб"]),
        ("Другие планеты", ["Марс", "Татуин", "Пандора", "Солярис"]),
    ];

    [SetUp]
    public void Setup()
    {
        if (TestEnvironment.ScreenshotFolder is not { Length: > 0 })
        {
            Assert.Ignore("The folder for images is not set");
        }
    }

    /// <summary>
    /// On a Mac the menu is at the top of the screen, not in the window.
    /// </summary>
    private static void HideMenu(AppHost host) => host.Window.FindDescendant<NativeMenuBar>()!.IsVisible = false;

    private static async Task<string> CreatePackageAsync()
    {
        var folder = TestEnvironment.CreateFolder();
        var path = Path.Combine(folder, "Угадай место по кадрам.siq");

        using var document = SIDocument.Create("Угадай место по кадрам", "Редакция", File.Create(path));
        (document.Package.Language, document.Package.HasQualityControl) = ("ru-RU", true);
        document.Package.Tags.AddRange(["География", "Кино"]);
        document.Package.Info.Comments.Text = "В каждом вопросе шесть кадров, от сложного к простому, по 5 секунд на кадр.";
        var seed = 0;

        foreach (var roundName in new[] { "1-й раунд", "2-й раунд" })
        {
            var round = document.Package.CreateRound(RoundTypes.Standart, roundName);

            foreach (var (themeName, answers) in Themes)
            {
                var theme = round.CreateTheme(themeName);

                for (var i = 0; i < answers.Length; i++)
                {
                    var question = new Question { Price = 100 * (i + 1) };
                    var content = new List<ContentItem>();

                    for (var j = 1; j <= 6; j++)
                    {
                        var name = $"{answers[i]}_{seed}_{j}.jpg";
                        await document.Images.AddFileAsync(name, new MemoryStream(File.ReadAllBytes(Landscapes.Create(Path.Combine(folder, "images", name), seed * 7 + j))));
                        content.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name, Duration = TimeSpan.FromSeconds(5) });
                    }

                    question.Parameters[QuestionParameterNames.Question] = new StepParameter { Type = StepParameterTypes.Content, ContentValue = content };
                    question.Right.Add(answers[i]);
                    theme.Questions.Add(question);
                    seed++;
                }
            }
        }

        document.Save();
        return path;
    }

    [AvaloniaTest]
    public async Task Create()
    {
        using var host = await AppHost.StartAsync(await CreatePackageAsync(), 1360, 850);
        HideMenu(host);
        AppSettings.Default.View = ViewMode.TreeFull;
        var user = new TestUser(host);
        var theme = host.Document.Package.Rounds[0].Themes[0];

        host.Document.Navigate.Execute(theme.Questions[1]);
        await host.LayoutAsync(1500);
        theme.Questions[1].IsExpanded = true;
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("tree");

        await user.PressAsync(Key.P, command: true);
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("preview");
        await user.PressAsync(Key.Escape);

        // All questions are selected together with the package
        host.Document.Navigate.Execute(host.Document.Package);
        PackageTools.OpenBulkEdit(host.Document);
        var bulk = (BulkEditViewModel)user.Window.DataContext!;
        (bulk.Options.IsPriceEnabled, bulk.Options.FirstPrice, bulk.Options.PriceStep) = (true, 200, 200);
        (bulk.Options.IsDurationEnabled, bulk.Options.DurationMode, bulk.Options.TotalDuration) = (true, 1, 40);
        await host.WaitAsync(() => bulk.Changes.Count > 0);
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("bulk", user.Window);
        user.Window.Close();
        host.Document.Navigate.Execute(theme.Questions[1]);

        AppSettings.Default.View = ViewMode.Flat;
        AppSettings.Default.FlatScale = FlatScale.Question;
        AppSettings.Default.Edit = EditMode.FixedPanel;
        await host.LayoutAsync(2000);
        await host.ScreenshotAsync("tiles");
    }

    [AvaloniaTest]
    public async Task CreateCheck()
    {
        FakeSpellingEngine.Install().UnknownWords.Add("вулкон"); // Dictionaries of macOS are not available in tests

        try
        {
            await CreateCheckAsync();
        }
        finally
        {
            FakeSpellingEngine.Uninstall();
        }
    }

    private static async Task CreateCheckAsync()
    {
        using var host = await AppHost.StartAsync(await CreatePackageAsync(), 1360, 850);
        var user = new TestUser(host);
        var themes = host.Document.Package.Rounds[0].Themes;
        themes[0].Questions[2].Right[0] = "";
        themes[0].Questions[1].Info.Comments.Text = "Это не вулкон, а горный массив";
        themes[1].Questions[0].Info.Comments.Text = "Столица острова (Рейкьявик";
        themes[2].Questions[1].Model.GetContent().First().Value = "Пустыня Гоби.jpg";
        themes[3].Questions[0].Model.GetContent().First().Placement = ContentPlacements.Background;
        host.Document.Package.Rounds[1].Themes[2].Model.Name = "";
        host.Document.Package.Model.ID = "";

        PackageTools.OpenValidation(host.Document);
        (user.Window.Width, user.Window.Height) = (1116, 780);
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("check", user.Window);
        user.Window.Close();
    }

    [AvaloniaTest]
    public async Task CreateWizard()
    {
        var answers = Themes.SelectMany(theme => theme.Answers).ToArray();
        var folder = Path.Combine(TestEnvironment.CreateFolder(), "Кадры");

        foreach (var (i, j) in Enumerable.Range(0, answers.Length).SelectMany(i => Enumerable.Range(1, 6).Select(j => (i, j))))
        {
            Landscapes.Create(Path.Combine(folder, $"место{i + 1:00}_{j}.jpg"), i * 7 + j);
        }

        using var dialogs = new FakeWizardDialogs { ClipboardText = string.Join('\n', answers) };
        using var host = await AppHost.StartAsync(width: 1360, height: 850);
        HideMenu(host);
        PackageWizards.OpenMediaFolderWizard();
        var view = await host.GetPageAsync<MediaFolderWizardView>();
        var viewModel = (MediaFolderWizardViewModel)view.DataContext!;
        await host.DropFilesAsync(view, folder);
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        await new TestUser(host).PressAsync(Key.V, command: true);
        await host.WaitAsync(() => viewModel.Answers.IsComplete);

        // The real folder is a temporary one, and it can be a folder of Windows
        view.FindDescendant<TextBlock>(text => text.Text == viewModel.SourceName)!.Text = "/Users/author/Pictures/Кадры";
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("wizard");
    }

    [AvaloniaTest]
    public async Task CreateFrames()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.RIO.2011.1080p.mkv", "Фонтан (2006).mp4")[0]);
        await host.WaitAsync();
        await host.ScreenshotAsync("frames");
    }
}
