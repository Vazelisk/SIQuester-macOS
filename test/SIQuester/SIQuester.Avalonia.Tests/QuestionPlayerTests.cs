using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Player;
using SIQuester.ViewModel.Workspaces.Dialogs;
using System.Text.Json.Nodes;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Question preview: steps and their times.
/// </summary>
internal sealed class QuestionPlayerTests
{
    /// <summary>
    /// Opens a package whose question consists of the provided content.
    /// </summary>
    private static async Task<(AppHost host, QuestionPlayer player, List<string> messages)> CreateAsync(Action<AppHost, Question> edit, string roundType = RoundTypes.Standart)
    {
        var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];
        host.Document.Package.Rounds[0].Model.Type = roundType;
        edit(host, question.Model);

        var player = new QuestionPlayer(new QuestionPlayViewModel(question, host.Document));
        var messages = new List<string>();
        player.MessageSent += messages.Add;
        return (host, player, messages);
    }

    private static void SetBody(Question question, params ContentItem[] items) => question.Parameters[QuestionParameterNames.Question].ContentValue = [.. items];

    /// <summary>
    /// Typical question of a film quiz: six frames, five seconds each.
    /// </summary>
    private static void AddFrames(AppHost host, Question question) => SetBody(
        question,
        [
            .. Enumerable.Range(1, 6).Select(number =>
            {
                var name = $"film01_{number}.png";
                host.Document.Images.AddFile(TestPackages.CreatePicture(name));
                return new ContentItem { Type = ContentTypes.Image, Value = name, IsRef = true, Duration = TimeSpan.FromSeconds(5) };
            })
        ]);

    private static string? GetLastImage(IEnumerable<string> messages) =>
        messages.Select(message => JsonNode.Parse(message)!)
            .Where(message => (string?)message["type"] == "content" && message["content"]!.AsArray().Count > 0)
            .Select(message => (string?)message["content"]![0]!["value"])
            .LastOrDefault();

    [AvaloniaTest]
    public async Task SixFrames_ArePlayedWithRealTimes()
    {
        var (host, player, messages) = await CreateAsync(AddFrames);

        using (host)
        using (player)
        {
            player.Start();

            Assert.That(player.Steps.Select(step => step.Kind), Is.EqualTo(Enumerable.Repeat(PlayStepKind.Content, 6).Append(PlayStepKind.Answering).Append(PlayStepKind.Answer)));
            Assert.That(player.Title, Is.EqualTo("Кадр 1 из 6 · Изображение"));
            Assert.That(player.TimeText, Is.EqualTo("Осталось 0:05"));

            for (var frame = 0; frame < 6; frame++)
            {
                Assert.That(player.StepIndex, Is.EqualTo(frame));
                Assert.That(player.Media.GetName(GetLastImage(messages)!), Is.EqualTo($"film01_{frame + 1}.png"));

                player.Advance(TimeSpan.FromSeconds(4.9));
                Assert.That(player.StepIndex, Is.EqualTo(frame));
                Assert.That(player.Remaining!.Value.TotalSeconds, Is.EqualTo(0.1).Within(0.001));
                Assert.That(player.StepProgress, Is.EqualTo(0.98).Within(0.001));
                player.Advance(TimeSpan.FromSeconds(0.1));
            }

            Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answering));
            player.Advance(TimeSpan.FromSeconds(5));
            Assert.That(player.Step.Kind, Is.EqualTo(PlayStepKind.Answer));
            player.Advance(TimeSpan.FromSeconds(3));
            Assert.That(player.IsFinished, Is.True);
            Assert.That(player.IsPlaying, Is.False);
            Assert.That(player.Title, Is.EqualTo("Вопрос завершён"));
        }
    }

    [AvaloniaTest]
    public async Task Frames_CanBeSkipped_InBothDirections()
    {
        var (host, player, messages) = await CreateAsync(AddFrames);

        using (host)
        using (player)
        {
            player.Start();

            string? currentImage() => player.Media.GetName(GetLastImage(messages)!);

            player.Next();
            player.Next();
            Assert.That(currentImage(), Is.EqualTo("film01_3.png"));
            Assert.That(player.TimeText, Is.EqualTo("Осталось 0:05"), "Every frame has its own time");

            player.Previous();
            Assert.That(currentImage(), Is.EqualTo("film01_2.png"));

            player.MoveTo(5);
            Assert.That(currentImage(), Is.EqualTo("film01_6.png"));

            // Playback goes on until it is paused
            Assert.That(player.IsPlaying, Is.True);
            player.TogglePlay();
            player.Advance(TimeSpan.FromMinutes(1));
            Assert.That(player.StepIndex, Is.EqualTo(5));
            Assert.That(player.TimeText, Is.EqualTo("Пауза, осталось 0:05"));

            player.ShowAnswer();
            Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answer));
            Assert.That(player.CanShowAnswer, Is.False);

            player.Next();
            Assert.That(player.IsFinished, Is.True);
            player.Next();
            Assert.That(player.StepIndex, Is.EqualTo(7), "Nothing happens after the end");

            player.Previous();
            Assert.That(player.IsFinished, Is.False);
            Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answer));

            player.TogglePlay();
            Assert.That(player.IsPlaying, Is.True);
        }
    }

    [AvaloniaTest]
    public async Task MissingFile_IsReported_AndThePlaybackGoesOn()
    {
        var (host, player, messages) = await CreateAsync((_, question) => SetBody(
            question,
            new ContentItem { Type = ContentTypes.Image, Value = "нет.jpg", IsRef = true, WaitForFinish = false },
            new ContentItem { Type = ContentTypes.Text, Value = "Что это?" }));

        using (host)
        using (player)
        {
            player.Start();

            var content = JsonNode.Parse(messages[^1])!["content"]!.AsArray();
            Assert.That(content.Select(item => (string?)item!["value"]), Is.EqualTo(new[] { "Файл не найден: нет.jpg", "Что это?" }));
            Assert.That(player.Error, Does.Contain("нет.jpg"));

            player.Next();
            Assert.That(player.Error, Is.Null);
            Assert.That(PlayerPageClient.GetCode(JsonNode.Parse(messages[^1])!), Is.EqualTo("B"));
        }
    }

    [AvaloniaTest]
    public async Task Sound_LastsAsLongAsTheFile()
    {
        var (host, player, messages) = await CreateAsync((_, question) => SetBody(
            question,
            new ContentItem { Type = ContentTypes.Audio, Value = "https://example.com/a.mp3", Placement = ContentPlacements.Background }));

        using (host)
        using (player)
        {
            // The simple board does not play sound: the step waits for the user
            player.Start();
            player.Advance(TimeSpan.FromMinutes(5));
            Assert.That(player.StepIndex, Is.Zero);
            Assert.That(player.TimeText, Is.EqualTo("Нажмите «Дальше», чтобы продолжить"));

            player.CanPlayMedia = true;
            Assert.That(player.TimeText, Is.EqualTo("Загрузка…"));
            player.OnMediaOpened(ContentTypes.Audio, TimeSpan.FromSeconds(7.5));
            Assert.That(player.TimeText, Is.EqualTo("Осталось 0:08"));

            // Pause stops the sound
            messages.Clear();
            player.TogglePlay();
            player.TogglePlay();
            Assert.That(messages, Is.EqualTo(new[] { PlayerMessages.StopMedia, PlayerMessages.ResumeMedia }));

            player.Advance(TimeSpan.FromSeconds(6));
            player.OnMediaEnded(ContentTypes.Video);
            player.Advance(TimeSpan.FromMilliseconds(1));
            Assert.That(player.StepIndex, Is.Zero, "This video does not belong to the step");
            player.OnMediaEnded(ContentTypes.Audio);
            player.Advance(TimeSpan.FromMilliseconds(1));
            Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answering));

            // The game interrupts too long files
            player.Start();
            player.OnMediaOpened(ContentTypes.Audio, TimeSpan.FromMinutes(10));
            Assert.That(player.TimeText, Is.EqualTo("Осталось 2:00"));

            player.OnMediaFailed("Ошибка");
            Assert.That(player.Error, Is.EqualTo("Ошибка"));
            Assert.That(player.IsPlaying, Is.False);
        }
    }

    [AvaloniaTest]
    public async Task FinalRound_UsesHiddenStakes_WithoutAnnouncement()
    {
        var (host, player, _) = await CreateAsync((_, _) => { }, RoundTypes.Final);

        using (host)
        using (player)
        {
            Assert.That(player.Steps.Select(step => step.Title), Is.EqualTo(new[] { "Вопрос · Текст", "Отвечают все игроки", "Правильный ответ" }));
            Assert.That(player.Steps[1].Duration, Is.EqualTo(TimeSpan.FromSeconds(45)));
            Assert.That(player.Caption, Is.EqualTo("R1T1"), "Questions of the final round have no price");
        }
    }

    [AvaloniaTest]
    public async Task EmptyAnswer_IsExplained()
    {
        var (host, player, messages) = await CreateAsync((_, question) => question.Right[0] = "");

        using (host)
        using (player)
        {
            player.Start();
            player.ShowAnswer();
            Assert.That((string?)JsonNode.Parse(messages[^1])!["content"]![0]!["value"], Is.EqualTo("Правильный ответ не задан"));
        }

        (host, player, messages) = await CreateAsync((_, question) =>
        {
            question.Right[0] = "";
            question.Parameters[QuestionParameterNames.AnswerType] = new StepParameter { SimpleValue = StepParameterValues.SetAnswerTypeType_ManagedByClient };
        });

        using (host)
        using (player)
        {
            player.Start();
            player.ShowAnswer();
            Assert.That((string?)JsonNode.Parse(messages[^1])!["content"]![0]!["value"], Is.EqualTo("Ответ проверяет сама мини-игра"));
        }
    }

    [AvaloniaTest]
    public async Task Description_ContainsEverythingThatIsNotOnTheBoard()
    {
        var (host, player, _) = await CreateAsync((_, question) =>
        {
            question.TypeName = QuestionTypes.ForAll;
            question.Parameters[QuestionParameterNames.AnswerType] = new StepParameter { SimpleValue = StepParameterValues.SetAnswerTypeType_Number };
            question.Parameters[QuestionParameterNames.AnswerDeviation] = new StepParameter { SimpleValue = "5" };
            question.Parameters[QuestionParameterNames.AnswerDuration] = new StepParameter { SimpleValue = "20" };
        });

        using (host)
        using (player)
        {
            Assert.That(player.Description, Is.EqualTo("R1 · R1T1, 100 · Для всех · Ответ: Число ± 5 · Время на ответ: 20 с"));
            Assert.That(player.Steps.Single(step => step.Kind == PlayStepKind.Answering).Duration, Is.EqualTo(TimeSpan.FromSeconds(20)));
        }
    }

    [Test]
    public void ContentTime_FollowsTheRulesOfTheGame()
    {
        static ContentItem text(string value, int seconds = 0) => new() { Type = ContentTypes.Text, Value = value, Duration = TimeSpan.FromSeconds(seconds) };
        static ContentItem image(int seconds = 0) => new() { Type = ContentTypes.Image, Value = "1.jpg", IsRef = true, Duration = TimeSpan.FromSeconds(seconds) };
        static ContentItem audio(int seconds = 0) => new() { Type = ContentTypes.Audio, Value = "1.mp3", Placement = ContentPlacements.Background, Duration = TimeSpan.FromSeconds(seconds) };
        static (double, bool) time(bool isAnswer, bool isLast, params ContentItem[] items) => PlayTimes.GetContent(items, isAnswer, isLast) is var result ? (result.duration.TotalSeconds, result.hasOpenMedia) : default;

        var longText = new string('а', 200);

        Assert.Multiple(() =>
        {
            Assert.That(time(false, true, text(longText)), Is.EqualTo((10.0, false)), "20 characters per second");
            Assert.That(time(false, false, text(longText)), Is.EqualTo((12.0, false)), "A pause between parts of the question");
            Assert.That(time(true, true, text(longText)), Is.EqualTo((12.0, false)), "A pause after the answer");
            Assert.That(time(false, true, text(longText, 3)), Is.EqualTo((3.0, false)));
            Assert.That(time(false, true, text("А")), Is.EqualTo((1.0, false)));
            Assert.That(time(false, true, image()), Is.EqualTo((5.0, false)));
            Assert.That(time(false, true, image(7), image(3)), Is.EqualTo((10.0, false)));
            Assert.That(time(false, true, image(7), audio()), Is.EqualTo((7.0, true)));
            Assert.That(time(false, true, image(7), audio(20)), Is.EqualTo((20.0, false)));
        });
    }

    [Test]
    public void PriceText_DescribesAvailableChoice()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PlayTimeline.GetPriceText(new NumberSet(500)), Is.EqualTo("500"));
            Assert.That(PlayTimeline.GetPriceText(new NumberSet { Minimum = 100, Maximum = 500, Step = 400 }), Is.EqualTo("100 или 500"));
            Assert.That(PlayTimeline.GetPriceText(new NumberSet { Minimum = 100, Maximum = 500, Step = 100 }), Is.EqualTo("100–500 с шагом 100"));
            Assert.That(PlayTimeline.GetPriceText(new NumberSet { Minimum = 100, Maximum = 500 }), Is.EqualTo("100–500"));
            Assert.That(PlayTimeline.GetPriceText(new NumberSet()), Is.EqualTo("Минимум или максимум в раунде"));
        });
    }

    [Test]
    public void Point_IsMarkedOnTheImage()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "source.png");

        using (var bitmap = new SkiaSharp.SKBitmap(400, 200))
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
        {
            canvas.Clear(SkiaSharp.SKColors.White);
            canvas.Flush();
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            using var file = File.Create(path);
            data.SaveTo(file);
        }

        var result = PointMarker.TryCreate(path, "0.25,0.5,2", 0.1);
        using var marked = SkiaSharp.SKBitmap.Decode(result);

        Assert.That((marked.Width, marked.Height), Is.EqualTo((400, 200)));
        Assert.That(marked.GetPixel(100, 100).Green, Is.GreaterThan(marked.GetPixel(100, 100).Red + 60), "The point is green");
        Assert.That(marked.GetPixel(300, 100).Red, Is.GreaterThan(250), "The rest of the image is not changed");
        Assert.That(PointMarker.TryCreate(path, "", 0.1), Is.Null);
        Assert.That(PointMarker.TryCreate(TestPackages.CreatePicture("broken.jpg").Replace("broken", "missing"), "0.5,0.5", 0.1), Is.Null);
    }
}
