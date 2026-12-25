using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using System.Globalization;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Describes questions by short texts.
/// </summary>
internal static class QuestionSummary
{
    /// <summary>
    /// Gets the question body: the beginning of the text and the number of media files.
    /// </summary>
    public static string GetContent(Question question)
    {
        if (question.Price == Question.InvalidPrice)
        {
            return Resources.EmptyQuestion;
        }

        var items = GetBody(question);
        var parts = new List<string>();

        if (items.FirstOrDefault(item => item.Type == ContentTypes.Text && !string.IsNullOrWhiteSpace(item.Value)) is { } text)
        {
            parts.Add(ToSingleLine(text.Value));
        }

        foreach (var media in items.Where(item => item.Type != ContentTypes.Text).GroupBy(item => item.Type))
        {
            parts.Add(GetMediaCount(media.Key, media.Count()));
        }

        return string.Join(" + ", parts);
    }

    private static string GetMediaCount(string contentType, int count) => contentType switch
    {
        ContentTypes.Image => Loc.T($"{count} {Loc.Plural(count, "изображение", "изображения", "изображений")}", $"{count} {(count == 1 ? "image" : "images")}"),
        ContentTypes.Audio => Loc.T($"{count} аудио", $"{count} audio"),
        ContentTypes.Video => Loc.T($"{count} видео", $"{count} video"),
        ContentTypes.Html => $"{count} HTML",
        _ => $"{count} {contentType}"
    };

    /// <summary>
    /// Gets items of the question body.
    /// </summary>
    public static IReadOnlyList<ContentItem> GetBody(Question question) => GetItems(question, QuestionParameterNames.Question);

    /// <summary>
    /// Gets items of a content parameter.
    /// </summary>
    public static IReadOnlyList<ContentItem> GetItems(Question question, string parameterName) =>
        question.Parameters.TryGetValue(parameterName, out var parameter) && parameter.ContentValue != null ? parameter.ContentValue : [];

    /// <summary>
    /// Gets durations of content items: "6 × 5 с", "авто, 8 с".
    /// </summary>
    public static string GetDuration(IReadOnlyList<ContentItem> items)
    {
        var parts = new List<string>();
        var hasNumbers = false;

        for (var i = 0; i < items.Count;)
        {
            var duration = items[i].Duration;
            var count = items.Skip(i).TakeWhile(item => item.Duration == duration).Count();
            var value = duration == TimeSpan.Zero ? Loc.T("авто", "auto") : FormatSeconds(duration);

            hasNumbers |= duration != TimeSpan.Zero;
            parts.Add(count > 1 && duration != TimeSpan.Zero ? $"{count} × {value}" : value);
            i += count;
        }

        return string.Join(", ", parts) + (hasNumbers ? $" {Resources.Seconds}" : "");
    }

    /// <summary>
    /// Formats a number of seconds without the unit.
    /// </summary>
    public static string FormatSeconds(TimeSpan duration) => duration.TotalSeconds.ToString("0.##", CultureInfo.CurrentUICulture);

    /// <summary>
    /// Gets the right answer.
    /// </summary>
    public static string GetAnswer(Question question)
    {
        var right = question.Right.FirstOrDefault() ?? "";

        switch (GetAnswerType(question))
        {
            case StepParameterValues.SetAnswerTypeType_ManagedByClient:
                return Resources.SetAnswerTypeType_ManagedByClient;

            case StepParameterValues.SetAnswerTypeType_Select:
                if (right.Length == 0
                    || !question.Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var options)
                    || options.GroupValue?.TryGetValue(right, out var option) != true
                    || option?.ContentValue?.FirstOrDefault() is not { } item)
                {
                    return right;
                }

                return $"{right}: {(item.Type == ContentTypes.Text ? ToSingleLine(item.Value) : GetMediaCount(item.Type, 1))}";

            case StepParameterValues.SetAnswerTypeType_Number:
                var deviation = question.Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var parameter) ? parameter.SimpleValue : "";
                return deviation is "" or "0" ? right : $"{right} ± {deviation}";

            case StepParameterValues.SetAnswerTypeType_Point:
                return PointGeometry.TryParse(right, out var point, out _) ? $"({PointGeometry.FormatNumber(point.X)}; {PointGeometry.FormatNumber(point.Y)})" : right;

            default:
                return string.Join(", ", question.Right.Where(answer => !string.IsNullOrWhiteSpace(answer)));
        }
    }

    /// <summary>
    /// Gets the answer type of the question.
    /// </summary>
    public static string GetAnswerType(Question question) =>
        question.Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var parameter)
            ? parameter.SimpleValue
            : StepParameterValues.SetAnswerTypeType_Text;

    /// <summary>
    /// Replaces line breaks by spaces.
    /// </summary>
    public static string ToSingleLine(string text) => text.ReplaceLineEndings(" ").Trim();
}
