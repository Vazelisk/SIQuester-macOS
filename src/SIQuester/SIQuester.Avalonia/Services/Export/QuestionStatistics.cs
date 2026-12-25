using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Numbers of questions and of their files in a part of a package.
/// </summary>
internal readonly record struct QuestionStatistics(int QuestionCount, int FileCount, long FileSize)
{
    /// <summary>
    /// Counts questions of themes. A file used several times is counted once.
    /// </summary>
    public static QuestionStatistics Create(QDocument document, IEnumerable<ThemeViewModel> themes)
    {
        var questions = themes.SelectMany(theme => theme.Questions).Where(question => question.Model.Price != Question.InvalidPrice).ToArray();

        var sizes = questions
            .SelectMany(question => question.Model.GetContent())
            .Where(item => item is { IsRef: true, Type: not ContentTypes.Text })
            .Select(item => (item.Type, item.Value))
            .Distinct()
            .Select(file => document.TryGetCollectionByMediaType(file.Type)?.GetLength(file.Value) ?? -1)
            .Where(size => size >= 0) // Missing files have a negative length
            .ToArray();

        return new QuestionStatistics(questions.Length, sizes.Length, sizes.Sum());
    }

    public override string ToString()
    {
        var questions = $"{QuestionCount} {Loc.T(Loc.Plural(QuestionCount, "вопрос", "вопроса", "вопросов"), QuestionCount == 1 ? "question" : "questions")}";
        return FileCount > 0 ? $"{questions} · {Tools.MediaOptimizer.FileSize.Format(FileSize)}" : questions;
    }
}
