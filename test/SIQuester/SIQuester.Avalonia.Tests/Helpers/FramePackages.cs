using SIPackages;
using SIPackages.Core;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Creates packages where every question is a sequence of pictures.
/// </summary>
internal static class FramePackages
{
    /// <summary>
    /// Creates a package with a single round. Names: theme "Тема 1", picture "1-2_3.jpg" (theme, question, frame), answer "Фильм 1-2".
    /// </summary>
    /// <returns>Path to the package.</returns>
    public static string Create(int themes, int questions, int frames)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "frames.siq");
        var folder = TestEnvironment.CreateFolder();

        using var stream = File.Create(path);
        using var document = SIDocument.Create("Кадры", "Автор", stream);
        document.Package.Tags.Add("Кино");
        var round = new Round { Name = "Раунд" };
        var number = 0;

        for (var t = 1; t <= themes; t++)
        {
            var theme = new Theme { Name = $"Тема {t}" };

            for (var q = 1; q <= questions; q++)
            {
                var question = TestPackages.CreateQuestion(100 * q, "", $"Фильм {t}-{q}");
                var content = question.Parameters[QuestionParameterNames.Question].ContentValue!;
                content.Clear();

                for (var i = 1; i <= frames; i++)
                {
                    var name = $"{t}-{q}_{i}.jpg";

                    // Real frames have different proportions
                    var file = TestPictures.Create(Path.Combine(folder, name), 640, i % 3 == 0 ? 480 : 360, ++number);
                    document.Images.AddFileAsync(name, new MemoryStream(File.ReadAllBytes(file))).GetAwaiter().GetResult();
                    content.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name, Duration = TimeSpan.FromSeconds(5) });
                }

                theme.Questions.Add(question);
            }

            round.Themes.Add(theme);
        }

        document.Package.Rounds.Add(round);
        document.Save();
        return path;
    }
}
