using SIPackages;
using SIPackages.Core;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Creates packages for tests.
/// </summary>
internal static class TestPackages
{
    /// <summary>
    /// Smallest valid PNG file (1x1).
    /// </summary>
    public static byte[] Picture { get; } = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    /// <summary>
    /// Creates a package with text questions. Names: round "R1", theme "R1T1", answer "R1T1Q1".
    /// </summary>
    /// <returns>Path to the package.</returns>
    public static string CreateSimple(int rounds = 1, int themes = 1, int questions = 3)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "simple.siq");

        using var stream = File.Create(path);
        using var document = SIDocument.Create("Тестовый пакет", "Автор", stream);
        document.Package.Tags.Add("Тест");

        for (var r = 1; r <= rounds; r++)
        {
            var round = new Round { Name = $"R{r}" };

            for (var t = 1; t <= themes; t++)
            {
                var theme = new Theme { Name = $"R{r}T{t}" };

                for (var q = 1; q <= questions; q++)
                {
                    theme.Questions.Add(CreateQuestion(100 * r * q, $"Вопрос {r}-{t}-{q}", $"R{r}T{t}Q{q}"));
                }

                round.Themes.Add(theme);
            }

            document.Package.Rounds.Add(round);
        }

        document.Save();
        return path;
    }

    public static Question CreateQuestion(int price, string text, string answer)
    {
        var question = new Question { Price = price };

        question.Parameters[QuestionParameterNames.Question] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = text }]
        };

        question.Right.Add(answer);
        return question;
    }

    /// <summary>
    /// Creates a picture file and returns its path.
    /// </summary>
    public static string CreatePicture(string name)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllBytes(path, Picture);
        return path;
    }
}
