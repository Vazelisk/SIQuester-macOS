using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Views.Player;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Question preview: messages sent to the original page for all question types.
/// </summary>
internal sealed class PreviewMessagesTests
{
    /// <summary>
    /// Messages which the original editor sends for every "Next" click. Obtained by running the original code with the demo package.
    /// </summary>
    /// <remarks>
    /// E - end of pressing, S - reading speed, C - screen content, A - background sound, B - button, R - replic, RA - simple answer, RAS - complex answer,
    /// L - options layout, O - option, X - right option.
    /// </remarks>
    private static readonly string[] OriginalMessages =
    [
        "E S C(text) | E B | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S B | E R RA C(text)",
        "",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E B | E R RA C(text)",
        "E S R(…) | E C(text) | E B | E R RA C(text)",
        "E S C(image) | E R(…) | E B | E R RA C(text)",
        "E S A(audio) | E B | E R RA C(text)",
        "E S C(video) | E B | E R RA C(text)",
        "E S A(audio) C(text) | E B | E R RA C(text)",
        "E S A(audio) C(image) | E B | E R RA C(text)",
        "E S C(text) | E B | E R RAS C(image)",
        "E S C(text) | E B | E R RAS A(audio)",
        "E S C(text) | E B | E R RAS C(video)",
        "E S C(image+image+image+image) | E B | E R RA C(text)",
        "E S C(image+text) | E B | E R RA C(text)",
        "E S C(text+image) | E B | E R RA C(text)",
        "E S L OA OB OC OD C(text) | E B | E R X3",
        "E S C(text) | E B | E R RA C(text)",
        "E S C(text+image) | E B | E R",
        "E S C(text) | E B | E R RA C(text)",
        "E S C(html) | E C(text) | E B | E R RA C(text)",
        "E S C(html) | E C(text) | E B | E R RA C(text)",
        "E S C(text) | E C(html) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
        "E S C(text) | E R(…) | E R RA C(text)",
    ];

    /// <summary>
    /// Additions of this version: announcements of special questions and texts for questions which the original shows as an empty screen.
    /// </summary>
    private static readonly Dictionary<int, string> Additions = new()
    {
        [2] = "QT(stake)",
        [3] = "QT(secret) R(…)",
        [4] = "QT(secret) R(…)",
        [5] = "QT(secret) R(…)",
        [6] = "QT(secretPublicPrice) R(…)",
        [7] = "QT(secretNoQuestion) R(…)",
        [8] = "QT(noRisk)",
        [11] = "QT(stakeAll)",
        [12] = "QT(forAll)",
        [32] = "QT(forAll)",
    };

    private static readonly Dictionary<(int question, int click), string> Notes = new()
    {
        [(7, 0)] = " C(text)",
        [(9, 0)] = " C(text)",
        [(9, 1)] = " C(text)",
        [(10, 0)] = "C(text)",
        [(28, 2)] = " RAS C(image)",
        [(32, 3)] = " C(text)",
    };

    [AvaloniaTest]
    public async Task Messages_AreTheSameAsInTheOriginalEditor([Range(1, 26, 9)] int start)
    {
        using var host = await DialogHost.StartWithDemoAsync();
        Assert.That(host.Questions, Has.Count.EqualTo(OriginalMessages.Length));

        for (var number = start; number < Math.Min(start + 9, OriginalMessages.Length + 1); number++)
        {
            var view = await host.OpenPreviewAsync(number);
            await host.User.ClickAsync(view.browserButton);

            using (var page = await PlayerPageClient.OpenAsync(host.App, host.OpenedAddress!))
            {
                var clicks = OriginalMessages[number - 1].Split(" | ").Select((click, index) => click + Notes.GetValueOrDefault((number, index))).ToList();

                // Unlike the original editor, a sound is not stopped before every click: in the game it goes on until the answer (the last click)
                for (var click = 0; click < Math.Max(1, clicks.Count - 1); click++)
                {
                    clicks[click] = clicks[click].StartsWith("E ", StringComparison.Ordinal) ? clicks[click][2..] : clicks[click];
                }

                // An empty screen is sent first, as in the original editor when the question is played again
                clicks[0] = $"C() {clicks[0]}".Trim();

                if (Additions.TryGetValue(number, out var announcement))
                {
                    clicks.Insert(0, announcement);
                }

                clicks[0] = $"LN(ru) E Q R T S {clicks[0]}";
                Assert.That(view.Player!.Steps, Has.Count.EqualTo(clicks.Count), $"Question {number}");

                // The playback is paused, so a sound is stopped after every step
                var hasSound = false;

                for (var click = 0; click < clicks.Count; click++)
                {
                    var step = view.Player.Steps[click];
                    var isSoundStep = step.Items.Any(item => item.Type is ContentTypes.Audio or ContentTypes.Video);
                    hasSound = isSoundStep || hasSound && step.Kind != PlayStepKind.Answer;
                    clicks[click] += hasSound ? " E" : "";
                }

                for (var click = 0; click < clicks.Count; click++)
                {
                    if (click > 0)
                    {
                        await page.PressAsync("Space");
                    }

                    var messages = await page.ReadAsync(clicks[click].Split(' ').Length);
                    Assert.That(PlayerPageClient.GetCodes(messages), Is.EqualTo(clicks[click]), $"Question {number}, step {click}");
                }

                Assert.That(page.Rest, Is.Empty, $"Question {number}");
            }

            await host.User.PressAsync(Key.Escape);
        }
    }
}
