using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Creates an example of a table which can be imported.
/// </summary>
internal static class TableTemplate
{
    /// <summary>
    /// Creates rows of the example. They are written from a real package, so the example always corresponds to the current format.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Create()
    {
        using var document = SIDocument.Create("", "");
        document.Package.Info.Authors.Clear();

        var first = AddTheme(document, Loc.T("1-й раунд", "Round 1"), Loc.T("Столицы", "Capitals"));

        first.Questions.Add(CreateQuestion(
            100,
            Loc.T("Столица Франции", "Capital of France"),
            Loc.T("Париж", "Paris")));

        first.Questions.Add(CreateQuestion(
            200,
            Loc.T("Этот город был столицей России с 1712 года", "This city became the capital of Russia in 1712"),
            Loc.T("Санкт-Петербург", "Saint Petersburg"),
            Loc.T("Петербург", "Petersburg")));

        first.Questions[1].Info.Comments.Text = Loc.T("Несколько верных ответов разделяются точкой с запятой", "Several right answers are separated by semicolons");

        var select = CreateQuestion(300, Loc.T("Столица Австралии", "Capital of Australia"), "B");
        SetOptions(select, Loc.T("Сидней", "Sydney"), Loc.T("Канберра", "Canberra"), Loc.T("Мельбурн", "Melbourne"), Loc.T("Перт", "Perth"));
        first.Questions.Add(select);

        var second = AddTheme(document, null, Loc.T("Кино", "Movies"));

        var frames = CreateQuestion(100, Loc.T("Назовите фильм", "Name the movie"), Loc.T("Титаник", "Titanic"), "Titanic");
        AddFile(frames, "film01_1.jpg", 5);
        AddFile(frames, "film01_2.jpg", 5);
        AddFile(frames, "film01_3.jpg", 5);
        frames.Info.Comments.Text = Loc.T("Имена файлов из папки с медиа. Длительность — в секундах", "File names from the media folder. Duration is in seconds");
        second.Questions.Add(frames);

        var stake = CreateQuestion(200, Loc.T("Год выхода фильма «Матрица»", "Release year of The Matrix"), "1999");
        QuestionFactory.SetType(stake, QuestionTypes.Stake);
        stake.Parameters[QuestionParameterNames.AnswerType] = QuestionFactory.CreateSimple(StepParameterValues.SetAnswerTypeType_Number);
        stake.Parameters[QuestionParameterNames.AnswerDeviation] = QuestionFactory.CreateSimple("1");
        stake.Parameters[QuestionParameterNames.AnswerDuration] = QuestionFactory.CreateSimple(20);
        second.Questions.Add(stake);

        var secret = CreateQuestion(300, Loc.T("Режиссёр «Сталкера»", "Director of Stalker"), Loc.T("Тарковский", "Tarkovsky"));
        QuestionFactory.SetType(secret, QuestionTypes.Secret);
        secret.Parameters[QuestionParameterNames.Theme].SimpleValue = Loc.T("Режиссёры", "Directors");
        secret.Parameters[QuestionParameterNames.Price].NumberSetValue = new NumberSet(300);
        secret.Info.Sources.Add("https://ru.wikipedia.org");
        second.Questions.Add(secret);

        var final = AddTheme(document, Loc.T("Финал", "Final"), Loc.T("Литература", "Literature"));
        document.Package.Rounds[^1].Type = RoundTypes.Final;
        final.Questions.Add(CreateQuestion(0, Loc.T("Автор «Войны и мира»", "Author of War and Peace"), Loc.T("Лев Толстой", "Leo Tolstoy"), Loc.T("Толстой", "Tolstoy")));

        return TableWriter.Write(document, false);
    }

    private static Theme AddTheme(SIDocument document, string? roundName, string name)
    {
        if (roundName != null)
        {
            document.Package.Rounds.Add(new Round { Name = roundName });
        }

        var theme = new Theme { Name = name };
        document.Package.Rounds[^1].Themes.Add(theme);
        return theme;
    }

    private static Question CreateQuestion(int price, string text, params IEnumerable<string> answers)
    {
        var question = new Question { Price = price };
        question.Parameters[QuestionParameterNames.Question] = QuestionFactory.CreateContent([QuestionFactory.CreateText(text)]);
        question.Right.AddRange(answers.Distinct());
        return question;
    }

    private static void AddFile(Question question, string name, int seconds)
    {
        var file = ContentCell.CreateFile(name);
        file.Duration = TimeSpan.FromSeconds(seconds);
        question.Parameters[QuestionParameterNames.Question].ContentValue!.Add(file);
    }

    private static void SetOptions(Question question, params IEnumerable<string> options)
    {
        var group = new StepParameters();

        foreach (var (index, option) in options.Index())
        {
            group[IndexLabelHelper.GetIndexLabel(index)] = QuestionFactory.CreateContent([QuestionFactory.CreateText(option)]);
        }

        question.Parameters[QuestionParameterNames.AnswerType] = QuestionFactory.CreateSimple(StepParameterValues.SetAnswerTypeType_Select);
        question.Parameters[QuestionParameterNames.AnswerOptions] = new StepParameter { Type = StepParameterTypes.Group, GroupValue = group };
    }
}
