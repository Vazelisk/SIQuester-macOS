using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Replace;
using SIQuester.Mac.Tools.Validation;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Bulk operations without the window.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class BulkEditTests
{
    private static readonly ContentScope Images = new(ContentKinds.Image);

    private static Task<AppHost> StartAsync(int rounds = 2, int themes = 2, int questions = 5) =>
        AppHost.StartAsync(TestPackages.CreateSimple(rounds, themes, questions));

    private static IEnumerable<QuestionViewModel> GetQuestions(QDocument document) =>
        document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions);

    private static int[] Prices(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Model.Price)];

    private static string[] Answers(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Right.FirstOrDefault() ?? "")];

    /// <summary>
    /// Applies operations to the items (to all questions by default) and checks the preview, undo and redo.
    /// </summary>
    private static BulkPreview Apply(QDocument document, IEnumerable<IItemViewModel>? items, params BulkOperation[] operations)
    {
        items = [.. items ?? GetQuestions(document)];
        var before = PackageAssert.GetXml(document);
        var paths = BulkPreview.GetItems(document.Package).Where(item => items.Contains(item.Item)).Select(item => item.Path).ToArray();
        var preview = BulkPreview.Create(document.Document.Package.Clone(), paths, operations, App.Current!.Services);

        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before), "The preview must not change the document");

        var stepCount = 0;
        void onChanged() => stepCount++;
        document.OperationsManager.Changed += onChanged;
        var notes = BulkEditor.Apply(new BulkSelection(document, items), operations);
        document.OperationsManager.Changed -= onChanged;

        Assert.That(notes.Texts, Is.EqualTo(preview.Notes));
        Assert.That(stepCount, Is.EqualTo(preview.Changes.Count == 0 ? 0 : 1), "An operation without changes must not create an undo step");

        if (preview.Changes.Count == 0)
        {
            Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before), "The preview has missed changes");
        }
        else
        {
            PackageAssert.IsSingleStep(document, before);
        }

        return preview;
    }

    /// <summary>
    /// Creates a question with pictures.
    /// </summary>
    private static Question CreatePictureQuestion(int count, int seconds = 5)
    {
        var question = TestPackages.CreateQuestion(100, "", "Фильм");
        var items = question.Parameters[QuestionParameterNames.Question].ContentValue!;
        items.Clear();

        for (var i = 1; i <= count; i++)
        {
            items.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = $"{i}.jpg", Duration = TimeSpan.FromSeconds(seconds) });
        }

        return question;
    }

    private static int[] Durations(QuestionViewModel question) =>
        [.. QuestionSummary.GetBody(question.Model).Select(item => (int)item.Duration.TotalSeconds)];

    private static QuestionViewModel Add(QDocument document, Question question)
    {
        var viewModel = new QuestionViewModel(question);
        document.Package.Rounds[0].Themes[0].Questions.Add(viewModel);
        return viewModel;
    }

    #region Prices

    [AvaloniaTest]
    public async Task Progression_DependsOnRound()
    {
        using var host = await StartAsync();
        var rounds = host.Document.Package.Rounds;

        var preview = Apply(host.Document, null, new PriceProgression(100, 50, true));

        Assert.That(Prices(rounds[0].Themes[1]), Is.EqualTo(new[] { 100, 150, 200, 250, 300 }));
        Assert.That(Prices(rounds[1].Themes[0]), Is.EqualTo(new[] { 200, 300, 400, 500, 600 }));
        Assert.That(preview.QuestionCount, Is.EqualTo(16), "Prices of the first questions are already correct");

        Assert.That((preview.Changes[0].Round, preview.Changes[0].Theme, preview.Changes[0].Element), Is.EqualTo(("R1", "R1T1", "200")));
        Assert.That((preview.Changes[0].OldValue, preview.Changes[0].NewValue), Is.EqualTo(("200", "150")));
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task Progression_KeepsEmptyAndFinalQuestions()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var rounds = document.Package.Rounds;
        rounds[0].Themes[0].Questions[1].SwitchEmpty.Execute(null);
        rounds[1].Model.Type = RoundTypes.Final;

        var preview = Apply(document, null, new PriceProgression(10, 10, false));

        Assert.That(Prices(rounds[0].Themes[0]), Is.EqualTo(new[] { 10, Question.InvalidPrice, 30, 40, 50 }));
        Assert.That(Prices(rounds[1].Themes[0]), Is.EqualTo(new[] { 200, 400, 600, 800, 1000 }));
        Assert.That(preview.Notes, Has.Count.EqualTo(2), "The user must know what has been skipped");
        Assert.That(preview.Notes, Has.Some.EndsWith(": 1").And.Some.EndsWith(": 10"));
    }

    [AvaloniaTest]
    public async Task Prices_AreMultiplied_AndNeverBecomeNegative()
    {
        using var host = await StartAsync(1, 1, 3);
        var theme = host.Document.Package.Rounds[0].Themes[0];

        Apply(host.Document, null, new PriceFormula(0.5, 25));
        Assert.That(Prices(theme), Is.EqualTo(new[] { 75, 125, 175 }));

        BulkEditor.Apply(new BulkSelection(host.Document, theme.Questions), [new PriceFormula(1, -1000)]);
        Assert.That(Prices(theme), Is.EqualTo(new[] { 0, 0, 0 }), "-1 is reserved for empty questions");
    }

    [AvaloniaTest]
    public async Task Price_IsSet_OnlyForSelectedQuestions()
    {
        using var host = await StartAsync(1, 2, 3);
        var themes = host.Document.Package.Rounds[0].Themes;

        Apply(host.Document, [themes[0].Questions[2], themes[1].Questions[0]], new PriceValue(500));

        Assert.That(Prices(themes[0]), Is.EqualTo(new[] { 100, 200, 500 }));
        Assert.That(Prices(themes[1]), Is.EqualTo(new[] { 500, 200, 300 }));
    }

    #endregion

    #region Question and answer types

    [AvaloniaTest]
    [TestCase(QuestionTypes.Secret, 3)]
    [TestCase(QuestionTypes.SecretPublicPrice, 3)]
    [TestCase(QuestionTypes.SecretNoQuestion, 2)]
    [TestCase(QuestionTypes.StakeAll, 0)]
    public async Task QuestionType_AddsRequiredParameters(string type, int parameterCount)
    {
        using var host = await StartAsync(1, 1, 3);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];

        var preview = Apply(host.Document, null, new QuestionTypeOperation(type));

        Assert.That(question.TypeName, Is.EqualTo(type));
        Assert.That(question.Parameters, Has.Count.EqualTo(1 + parameterCount));

        if (parameterCount > 0)
        {
            Assert.That(question.Model.Parameters[QuestionParameterNames.SelectionMode].SimpleValue, Is.EqualTo(StepParameterValues.SetAnswererSelect_ExceptCurrent));
            Assert.That(question.Model.Parameters[QuestionParameterNames.Price].NumberSetValue, Is.EqualTo(new NumberSet()));
        }

        Assert.That(preview.Changes.Count(change => change.Path.Question == 0), Is.EqualTo(1 + parameterCount), "New parameters must be shown");
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task AnswerType_ConvertsAnswers()
    {
        using var host = await StartAsync(1, 1, 3);
        var theme = host.Document.Package.Rounds[0].Themes[0];
        theme.Questions[1].Right[0] = "1961";
        theme.Questions[2].SwitchEmpty.Execute(null);

        Apply(host.Document, null, new AnswerTypeOperation(StepParameterValues.SetAnswerTypeType_Number));

        Assert.That(theme.Questions[0].IsNumericAnswer, Is.True);
        Assert.That(Answers(theme), Is.EqualTo(new[] { "0", "1961", "" }));
        Assert.That(theme.Questions[2].Parameters, Is.Empty, "An empty question must stay empty");
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task AnswerType_Select_IgnoresOldOptions()
    {
        using var host = await StartAsync(1, 1, 1);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var options = question.AnswerOptions!.Model.GroupValue!;
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Text);

        // Some generators leave options in a question with a text answer
        question.Parameters.AddParameter(QuestionParameterNames.AnswerOptions, new StepParameterViewModel(question, new StepParameter { Type = StepParameterTypes.Group, GroupValue = options }));

        Apply(host.Document, null, new AnswerTypeOperation(StepParameterValues.SetAnswerTypeType_Select));

        Assert.That(host.Messages, Is.Empty);
        Assert.That(question.AnswerOptions!.GroupValue, Has.Count.EqualTo(4));
        Assert.That(question.Right, Is.EqualTo(new[] { "A" }));
    }

    [AvaloniaTest]
    public async Task AnswerTime_IsSet_AndRemoved()
    {
        using var host = await StartAsync(1, 1, 2);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];

        Apply(host.Document, null, new AnswerTimeOperation(30));
        Assert.That(question.AnswerDuration, Is.EqualTo(30));
        Assert.That(question.Model.Parameters[QuestionParameterNames.AnswerDuration].SimpleValue, Is.EqualTo("30"));

        Apply(host.Document, null, new AnswerTimeOperation(null));
        Assert.That(question.Model.Parameters, Has.Count.EqualTo(1));
    }

    [AvaloniaTheory]
    [TestCase(AnswerVariants.WithoutYear, "Муха (1986)|The Fly", "Муха (1986)|Муха|The Fly")]
    [TestCase(AnswerVariants.WithoutYear, "Муха (1986)|муха|The Fly [1986]", "Муха (1986)|муха|The Fly [1986]|The Fly")]
    [TestCase(AnswerVariants.WithoutYear, "2001 год|1984|Левиафан (фильм)|(2014)|", "2001 год|1984|Левиафан (фильм)|(2014)|")]
    [TestCase(AnswerVariants.Separated, "Рио / RIO|Без лица / Face/Off", "Рио|RIO|Без лица|Face/Off")]
    [TestCase(AnswerVariants.Separated, "Рио / RIO|RIO", "Рио|RIO")]
    [TestCase(AnswerVariants.Separated, "Рио / RIO|Рио", "Рио|RIO")]
    [TestCase(AnswerVariants.Separated, "Рио|RIO|Рио / RIO", "Рио|RIO")]
    [TestCase(AnswerVariants.Separated, "Рио|Рио / rio|RIO|Рио", "Рио|RIO|Рио")]
    [TestCase(AnswerVariants.WithoutYear | AnswerVariants.WithoutSubtitle, " Муха |Олдбой: |: Олдбой", " Муха |Олдбой: |: Олдбой")]
    [TestCase(AnswerVariants.Separated | AnswerVariants.WithoutYear, "Человек из стали (2013) / Man of Steel", "Человек из стали (2013)|Человек из стали|Man of Steel")]
    [TestCase(AnswerVariants.WithoutSubtitle, "Терминатор: Генезис|2001: A Space Odyssey|Человек-муравей", "Терминатор: Генезис|Терминатор|2001: A Space Odyssey|Человек-муравей")]
    [TestCase(AnswerVariants.WithoutSubtitle | AnswerVariants.WithoutYear, "Дюна: Часть вторая (2024)", "Дюна: Часть вторая (2024)|Дюна: Часть вторая|Дюна")]
    [TestCase(AnswerVariants.WithoutYo, "Самолёты|Олдбой", "Самолёты|Самолеты|Олдбой")]
    public async Task Answers_AreAdded(AnswerVariants variants, string answers, string expected)
    {
        using var host = await StartAsync(1, 1, 1);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];
        question.Right.ClearOneByOne();
        Array.ForEach(answers.Split('|'), question.Right.Add);
        var before = question.Right.ToArray();

        Apply(host.Document, null, new AnswerVariantsOperation(variants));
        Assert.That(string.Join('|', question.Right), Is.EqualTo(expected));
        Assert.That(string.Join('|', question.Model.Right), Is.EqualTo(expected));

        // The second time there is nothing to add
        Apply(host.Document, null, new AnswerVariantsOperation(variants));
        Assert.That(string.Join('|', question.Right), Is.EqualTo(expected));

        if (expected != answers)
        {
            host.Document.OperationsManager.Undo.Execute(null);
        }

        Assert.That(question.Right, Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Answers_AreNotAdded_ToOtherAnswerTypes()
    {
        using var host = await StartAsync(1, 1, 2);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);
        question.Right[0] = "1982";
        var preview = Apply(host.Document, null, new AnswerVariantsOperation(AnswerVariants.WithoutYear));
        Assert.That(question.Right, Is.EqualTo(new[] { "1982" }));
        Assert.That(preview.Notes, Is.EqualTo(new[] { "Вопросы без текстовых ответов пропущены: 1" }));
    }

    [AvaloniaTest]
    public async Task Options_AreShuffledAndSorted_KeepingRightOne()
    {
        using var host = await StartAsync(1, 1, 1);
        var document = host.Document;
        var question = document.Package.Rounds[0].Themes[0].Questions[0];
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var options = question.AnswerOptions!.GroupValue!;

        foreach (var (index, value) in new[] { "10", "9", "2 000", "100" }.Index())
        {
            options[index].Value.ContentValue![0].Model.Value = value;
        }

        question.Right[0] = "C";

        string[] texts() => [.. options.Select(option => $"{option.Key}{option.Value.ContentValue![0].Model.Value}")];

        Apply(document, null, new AnswerOptionsOperation(true, 3));
        Assert.That(texts(), Is.Not.EqualTo(new[] { "A10", "B9", "C2 000", "D100" }));
        Assert.That(texts(), Has.Member($"{question.Right[0]}2 000"), "The right option has been lost");
        Assert.That(question.Model.Parameters[QuestionParameterNames.AnswerOptions].GroupValue!.Keys, Is.EqualTo(new[] { "A", "B", "C", "D" }));

        Apply(document, null, new AnswerOptionsOperation(false));
        Assert.That(texts(), Is.EqualTo(new[] { "A9", "B10", "C100", "D2 000" }), "Numbers must be sorted by value");
        Assert.That(question.Right, Is.EqualTo(new[] { "D" }));
        await PackageAssert.IsSavedAsync(host);
    }

    #endregion

    #region Content

    [AvaloniaTest]
    [TestCase(30, new[] { 5, 5, 5, 5, 5, 5 })]
    [TestCase(20, new[] { 4, 4, 3, 3, 3, 3 })]
    [TestCase(6, new[] { 1, 1, 1, 1, 1, 1 })]
    public async Task TotalTime_IsDistributedOverSixFrames(int total, int[] expected)
    {
        using var host = await StartAsync(1, 1, 1);
        var question = Add(host.Document, CreatePictureQuestion(6, 7));

        Apply(host.Document, [question], new DurationTotal(Images, total));

        Assert.That(Durations(question), Is.EqualTo(expected));
        Assert.That(Durations(question).Sum(), Is.EqualTo(total));
    }

    [AvaloniaTest]
    public async Task TotalTime_IsNotDistributed_WhenThereAreTooManyFrames()
    {
        using var host = await StartAsync(1, 1, 1);
        var question = Add(host.Document, CreatePictureQuestion(6));

        var preview = Apply(host.Document, [question], new DurationTotal(Images, 5));

        Assert.That(preview.Changes, Is.Empty);
        Assert.That(preview.Notes, Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task TotalTime_CountsItemsShownTogetherAsOneFrame()
    {
        using var host = await StartAsync(1, 1, 1);
        var model = CreatePictureQuestion(4, 0);
        var items = model.Parameters[QuestionParameterNames.Question].ContentValue!;
        items[0].WaitForFinish = false; // The first picture is shown together with the second one
        items.Insert(3, new ContentItem { Type = ContentTypes.Text, Value = "Подсказка" });
        var question = Add(host.Document, model);

        Apply(host.Document, [question], new DurationTotal(Images, 30));

        Assert.That(Durations(question), Is.EqualTo(new[] { 5, 5, 10, 0, 10 }), "The game adds up times of joined pictures");
    }

    [AvaloniaTest]
    public async Task Durations_AreSet_Multiplied_AndCleared()
    {
        using var host = await StartAsync(1, 1, 1);
        var model = CreatePictureQuestion(2);
        model.Parameters[QuestionParameterNames.Question].ContentValue!.Add(new ContentItem { Type = ContentTypes.Text, Value = "Текст" });

        model.Parameters[QuestionParameterNames.Answer] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "answer.jpg" }]
        };

        var question = Add(host.Document, model);
        var answer = question.Model.Parameters[QuestionParameterNames.Answer].ContentValue![0];

        Apply(host.Document, [question], new DurationFactor(new ContentScope(ContentKinds.Image | ContentKinds.Text, true), 1.5));
        Assert.That(Durations(question), Is.EqualTo(new[] { 8, 8, 0 }));
        Assert.That(answer.Duration, Is.EqualTo(TimeSpan.Zero), "An automatic duration must stay automatic");

        Apply(host.Document, [question], new DurationFactor(Images, 0.01));
        Assert.That(Durations(question), Is.EqualTo(new[] { 1, 1, 0 }), "Zero would mean an automatic duration");

        Apply(host.Document, [question], new DurationValue(new ContentScope(ContentKinds.Image, true), 12));
        Assert.That(Durations(question), Is.EqualTo(new[] { 12, 12, 0 }));
        Assert.That(answer.Duration, Is.EqualTo(TimeSpan.FromSeconds(12)));

        Apply(host.Document, [question], new DurationValue(Images, 0));
        Assert.That(Durations(question), Is.EqualTo(new[] { 0, 0, 0 }));
        Assert.That(answer.Duration, Is.EqualTo(TimeSpan.FromSeconds(12)), "The answer has not been selected");
    }

    [AvaloniaTest]
    public async Task Placement_AndWaiting_AreChanged()
    {
        using var host = await StartAsync(1, 1, 1);
        var model = CreatePictureQuestion(2);
        var items = model.Parameters[QuestionParameterNames.Question].ContentValue!;
        items.Add(new ContentItem { Type = ContentTypes.Text, Value = "Текст" });
        items.Add(new ContentItem { Type = ContentTypes.Audio, IsRef = true, Value = "1.mp3", Placement = ContentPlacements.Screen });
        var question = Add(host.Document, model);
        var all = new ContentScope(ContentKinds.Image | ContentKinds.Text | ContentKinds.Audio);

        Apply(host.Document, [question], new PlacementOperation(all, ContentPlacements.Replic));

        Assert.That(items.Select(item => item.Placement), Is.EqualTo(new[]
        {
            ContentPlacements.Screen, ContentPlacements.Screen, ContentPlacements.Replic, ContentPlacements.Background
        }));

        Apply(host.Document, [question], new WaitOperation(all, false));
        Assert.That(items.Select(item => item.WaitForFinish), Is.EqualTo(new[] { false, false, false, true }), "The last item cannot be joined");

        Apply(host.Document, [question], new WaitOperation(Images, true));
        Assert.That(items.Select(item => item.WaitForFinish), Is.EqualTo(new[] { true, true, false, true }));
    }

    #endregion

    #region Order

    [AvaloniaTest]
    public async Task Questions_AreSortedByPrice()
    {
        using var host = await StartAsync(1, 1, 5);
        var document = host.Document;
        var theme = document.Package.Rounds[0].Themes[0];

        foreach (var (index, price) in new[] { 300, 100, 500, 200, 100 }.Index())
        {
            theme.Questions[index].Model.Price = price;
        }

        theme.Questions[2].SwitchEmpty.Execute(null);

        Apply(document, null, new SortQuestions());

        Assert.That(Prices(theme), Is.EqualTo(new[] { 100, 100, Question.InvalidPrice, 200, 300 }));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q5", "", "R1T1Q4", "R1T1Q1" }));
        Assert.That(theme.Model.Questions, Is.EqualTo(theme.Questions.Select(question => question.Model)), "The model must have the same order");
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task Questions_AreShuffled_AndPricesStay()
    {
        using var host = await StartAsync(1, 2, 5);
        var document = host.Document;
        var themes = document.Package.Rounds[0].Themes;
        var selected = themes[0].Questions.Take(4).ToArray();

        var preview = Apply(document, selected, new ShuffleQuestions(1));

        Assert.That(Prices(themes[0]), Is.EqualTo(new[] { 100, 200, 300, 400, 500 }));
        Assert.That(Answers(themes[0]), Is.Not.EqualTo(new[] { "R1T1Q1", "R1T1Q2", "R1T1Q3", "R1T1Q4", "R1T1Q5" }));
        Assert.That(Answers(themes[0]), Is.EquivalentTo(new[] { "R1T1Q1", "R1T1Q2", "R1T1Q3", "R1T1Q4", "R1T1Q5" }));
        Assert.That(Answers(themes[0])[4], Is.EqualTo("R1T1Q5"), "Questions which are not selected keep their places");
        Assert.That(Answers(themes[1])[0], Is.EqualTo("R1T2Q1"));

        // The preview shows where every question goes
        var move = preview.Changes.First(change => change.Property == "Место в теме");
        Assert.That(Answers(themes[0])[int.Parse(move.NewValue) - 1], Is.EqualTo($"R1T1Q{move.OldValue}"));
    }

    #endregion

    #region Information and names

    [AvaloniaTest]
    public async Task Info_IsAdded_Replaced_AndCleared()
    {
        using var host = await StartAsync(1, 2, 2);
        var document = host.Document;
        var themes = document.Package.Rounds[0].Themes;
        var question = themes[0].Questions[0];
        question.Info.Authors.Add("Петров");
        question.Info.Comments.Text = "Старый";

        Apply(
            document,
            null,
            new InfoOperation(InfoField.Authors, InfoAction.Add, InfoTarget.Questions, "Иванов; Петров"),
            new InfoOperation(InfoField.Sources, InfoAction.Add, InfoTarget.Themes, "https://site.ru/?a=1;b=2"),
            new InfoOperation(InfoField.Comments, InfoAction.Add, InfoTarget.Questions, "Новый"),
            new InfoOperation(InfoField.ShowmanComments, InfoAction.Replace, InfoTarget.Questions, "Ведущему"));

        Assert.That(question.Info.Authors, Is.EqualTo(new[] { "Петров", "Иванов" }), "Existing authors must not be duplicated");
        Assert.That(themes[1].Questions[1].Info.Authors, Is.EqualTo(new[] { "Иванов", "Петров" }));
        Assert.That(themes.Select(theme => theme.Info.Sources.Single()), Is.All.EqualTo("https://site.ru/?a=1;b=2"), "The address must not be split");
        Assert.That(question.Info.Sources, Is.Empty);
        Assert.That(question.Info.Comments.Text, Is.EqualTo("Старый\nНовый"));
        Assert.That(themes[0].Questions[1].Info.Comments.Text, Is.EqualTo("Новый"));
        Assert.That(question.Info.ShowmanComments.Text, Is.EqualTo("Ведущему"));
        await PackageAssert.IsSavedAsync(host);


        Apply(
            document,
            null,
            new InfoOperation(InfoField.Authors, InfoAction.Replace, InfoTarget.Questions, "Сидоров"),
            new InfoOperation(InfoField.Sources, InfoAction.Clear, InfoTarget.Themes),
            new InfoOperation(InfoField.Comments, InfoAction.Clear, InfoTarget.Questions),
            new InfoOperation(InfoField.ShowmanComments, InfoAction.Clear, InfoTarget.Questions));

        Assert.That(question.Info.Authors, Is.EqualTo(new[] { "Сидоров" }));
        Assert.That(themes[0].Info.Sources, Is.Empty);
        Assert.That(question.Info.Comments.Text, Is.Empty);
        Assert.That(question.Info.ShowmanComments.HasValue, Is.False);
    }

    [AvaloniaTest]
    public async Task ThemesAndRounds_AreRenamed()
    {
        using var host = await StartAsync(3, 2, 1);
        var document = host.Document;
        var rounds = document.Package.Rounds;
        rounds[2].Model.Type = RoundTypes.Final;

        Apply(document, null, new ThemeNames("Тема {n}", false), new RoundNames("{n}-й раунд", true));

        Assert.That(rounds.SelectMany(round => round.Themes).Select(theme => theme.Model.Name), Is.EqualTo(Enumerable.Range(1, 6).Select(n => $"Тема {n}")));
        Assert.That(rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "1-й раунд", "2-й раунд", "R3" }));

        Apply(document, [rounds[1].Themes[1].Questions[0]], new ThemeNames("{r}.{n} {name}", true));
        Assert.That(rounds[1].Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Тема 3", "2.2 Тема 4" }), "Only the selected theme is renamed");
    }

    [AvaloniaTest]
    public async Task RoundType_IsChanged_AndEmptyItemsCanBeSelected()
    {
        using var host = await StartAsync(1, 1, 1);
        var document = host.Document;
        document.Package.AddRound.Execute(null);
        document.Package.Rounds[1].AddTheme.Execute(null);
        document.Package.AddRound.Execute(null);
        var rounds = document.Package.Rounds;

        var preview = Apply(
            document,
            [rounds[1].Themes[0], rounds[2]],
            new RoundTypeOperation(RoundTypes.Final),
            new ThemeNames("Финал {n}", true));

        Assert.That(rounds.Select(round => round.Model.Type), Is.EqualTo(new[] { RoundTypes.Standart, RoundTypes.Final, RoundTypes.Final }));
        Assert.That(rounds[1].Themes[0].Model.Name, Is.EqualTo("Финал 1"));
        Assert.That((preview.RoundCount, preview.ThemeCount, preview.QuestionCount), Is.EqualTo((2, 1, 0)));
    }

    #endregion

    #region Texts

    [TestCase("  Кто   это? ", TextCorrections.Trim | TextCorrections.CollapseSpaces, "Кто это?")]
    [TestCase("Это  \"Война и мир\" - роман...", TextCorrections.Typography, "Это  «Война и мир» — роман…")]
    [TestCase("ответ", TextCorrections.CapitalLetter, "Ответ")]
    [TestCase("https://site.ru", TextCorrections.CapitalLetter, "https://site.ru")]
    [TestCase("Ответ.", TextCorrections.RemoveFinalDot, "Ответ")]
    [TestCase("Продолжите фразу...", TextCorrections.RemoveFinalDot, "Продолжите фразу...")]
    [TestCase("Пушкин А. С.", TextCorrections.RemoveFinalDot, "Пушкин А. С.")]
    [TestCase("В 1961 г.", TextCorrections.RemoveFinalDot, "В 1961 г.")]
    [TestCase("Иванов и др.", TextCorrections.RemoveFinalDot, "Иванов и др.")]
    [TestCase("Точка. ", TextCorrections.None, "Точка. ")]
    public void Text_IsCorrected(string text, int corrections, string expected) =>
        Assert.That(TextCleaner.Clean(text, (TextCorrections)corrections, PackageTextKinds.Questions), Is.EqualTo(expected));

    [Test]
    public void LineBreaks_AreKeptInTexts_AndRemovedFromNames()
    {
        const string text = "Первая  строка  \nвторая";

        Assert.That(TextCleaner.Clean(text, TextCorrections.CollapseSpaces, PackageTextKinds.Questions), Is.EqualTo("Первая строка\nвторая"));
        Assert.That(TextCleaner.Clean(text, TextCorrections.CollapseSpaces, PackageTextKinds.Names), Is.EqualTo("Первая строка вторая"));
    }

    [AvaloniaTest]
    public async Task Texts_AreCleaned_AndTechnicalValuesAreKept()
    {
        using var host = await StartAsync(1, 1, 3);
        var document = host.Document;
        var theme = document.Package.Rounds[0].Themes[0];
        theme.Model.Name = " тема  первая. ";
        theme.Questions[0].Right[0] = "лев толстой.";
        theme.Questions[0].Parameters[0].Value.ContentValue![0].Model.Value = "кто  это?";
        theme.Questions[1].SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Point);
        theme.Questions[1].Right[0] = "0.5,0.5,1.";
        theme.Questions[2].Info.Authors.Add("@id");

        const TextCorrections all = TextCorrections.Trim | TextCorrections.CollapseSpaces | TextCorrections.RemoveFinalDot
            | TextCorrections.CapitalLetter | TextCorrections.Typography;

        Apply(document, null, new TextCleanupOperation(all, PackageTextKinds.All));

        Assert.That(theme.Model.Name, Is.EqualTo("Тема первая"));
        Assert.That(theme.Questions[0].Right[0], Is.EqualTo("Лев толстой"));
        Assert.That(theme.Questions[0].Model.GetText(), Is.EqualTo("Кто это?"));
        Assert.That(theme.Questions[1].Right[0], Is.EqualTo("0.5,0.5,1."), "Coordinates are not a text");
        Assert.That(theme.Questions[2].Info.Authors[0], Is.EqualTo("@id"));
    }

    #endregion

    /// <summary>
    /// Parameters left from previous types would be reported by the package check.
    /// </summary>
    [AvaloniaTest]
    public async Task ChangedTypes_PassPackageCheck()
    {
        using var host = await StartAsync(1, 1, 3);
        var document = host.Document;
        document.Package.Rounds[0].Themes[0].Questions[0].AnswerDuration = 20;

        foreach (var type in OptionLists.QuestionTypes.Keys.Concat(OptionLists.QuestionTypes.Keys.Reverse()))
        {
            Apply(document, null, new QuestionTypeOperation(type));
            check(type);
        }

        Apply(document, null, new QuestionTypeOperation(QuestionTypes.Default));

        foreach (var type in OptionLists.AnswerTypes.Keys.Concat(OptionLists.AnswerTypes.Keys.Reverse()))
        {
            Apply(document, null, new AnswerTypeOperation(type));
            check(type);
        }

        void check(string type)
        {
            using var snapshot = PackageSnapshot.Create(document);

            // Q06, Q07, Q08, Q09: new options, a number, a point and a file have to be specified by the author
            Assert.That(
                PackageValidator.Check(snapshot).Findings.Select(finding => finding.RuleId).Where(rule => rule[0] == 'Q').Except(["Q02", "Q06", "Q07", "Q08", "Q09"]),
                Is.Empty,
                type);
        }
    }

    [AvaloniaTest]
    public async Task SeveralOperations_AreOneUndoStep()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var theme = document.Package.Rounds[1].Themes[0];

        var preview = Apply(
            document,
            null,
            new TextCleanupOperation(TextCorrections.CapitalLetter, PackageTextKinds.Names),
            new ThemeNames("тема {n}", false),
            new AnswerOptionsOperation(true, 5),
            new AnswerTypeOperation(StepParameterValues.SetAnswerTypeType_Select),
            new PriceProgression(100, 100, false),
            new ShuffleQuestions(7),
            new QuestionTypeOperation(QuestionTypes.ForAll));

        Assert.That(theme.Model.Name, Is.EqualTo("Тема 3"), "Texts are cleaned after renaming");
        Assert.That(Prices(theme), Is.EqualTo(new[] { 100, 200, 300, 400, 500 }));
        Assert.That(theme.Questions.Select(question => question.Right[0]).Distinct().Count(), Is.GreaterThan(1), "Options are shuffled after the answer type is changed");
        Assert.That((preview.QuestionCount, preview.ThemeCount), Is.EqualTo((20, 4)));
        await PackageAssert.IsSavedAsync(host);
    }
}
