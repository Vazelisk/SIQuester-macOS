using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// General numbers of the package.
/// </summary>
internal sealed record PackageTotals
{
    /// <summary>
    /// Maximum size of a package for the game server.
    /// </summary>
    private const int SizeLimitMb = 100;

    /// <summary>
    /// Maximum size of a package with the quality control.
    /// </summary>
    private const int QualitySizeLimitMb = 150;

    /// <summary>
    /// Reading speed used by the game for texts without a duration, characters per second.
    /// </summary>
    private const double ReadingSpeed = 20;

    /// <summary>
    /// Time of showing pictures and HTML without a duration.
    /// </summary>
    private static readonly TimeSpan ImageTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The game stops audio and video without a duration after this time.
    /// </summary>
    private static readonly TimeSpan MaxMediaTime = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Time of choosing a question, pressing the button, answering and checking the answer. It depends on players, this is an average value.
    /// </summary>
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(20);

    public int Rounds { get; init; }

    public int Themes { get; init; }

    /// <summary>
    /// Number of questions without empty ones.
    /// </summary>
    public int Questions { get; init; }

    /// <summary>
    /// Time of showing the content of all questions.
    /// </summary>
    public TimeSpan ContentTime { get; init; }

    /// <summary>
    /// Approximate time of the whole game.
    /// </summary>
    public TimeSpan PlayTime { get; init; }

    public int FileCount { get; init; }

    /// <summary>
    /// Size of all media files in bytes.
    /// </summary>
    public long MediaSize { get; init; }

    /// <summary>
    /// Maximum allowed size of the package in bytes.
    /// </summary>
    public long SizeLimit { get; init; }

    /// <summary>
    /// Gets the maximum size of a package in megabytes.
    /// </summary>
    public static int GetSizeLimit(bool hasQualityControl) => hasQualityControl ? QualitySizeLimitMb : SizeLimitMb;

    public static PackageTotals Create(PackageSnapshot snapshot, MediaRules media)
    {
        var rounds = snapshot.Package.Rounds;
        var times = rounds.Select(round => GetRoundTime(round, media)).ToArray();

        return new PackageTotals
        {
            Rounds = rounds.Count,
            Themes = rounds.Sum(round => round.Themes.Count),
            Questions = rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Count(IsPlayable),
            ContentTime = TimeSpan.FromSeconds(times.Sum(time => time.Content)),
            PlayTime = TimeSpan.FromSeconds(times.Sum(time => time.Total)),
            FileCount = snapshot.Files.Count,
            MediaSize = snapshot.Files.Sum(file => Math.Max(0, file.Length)),
            SizeLimit = GetSizeLimit(snapshot.Package.HasQualityControl) * 1024L * 1024
        };
    }

    private static bool IsPlayable(Question question) => question.Price != Question.InvalidPrice;

    /// <summary>
    /// Gets the time of the round in seconds.
    /// </summary>
    private static (double Content, double Total) GetRoundTime(Round round, MediaRules media)
    {
        var isFinal = round.Type == RoundTypes.Final;

        // Players choose a single theme of the final and play its first question
        var questions = round.Themes
            .SelectMany(theme => isFinal ? theme.Questions.Take(1) : theme.Questions)
            .Where(IsPlayable)
            .Select(question => (Content: GetContentTime(question, media).TotalSeconds, Answer: GetAnswerTime(question).TotalSeconds))
            .ToArray();

        var (content, answer) = (questions.Sum(question => question.Content), questions.Sum(question => question.Answer));
        var divider = isFinal ? Math.Max(1, questions.Length) : 1;

        return (content / divider, (content + answer) / divider);
    }

    private static TimeSpan GetAnswerTime(Question question) =>
        question.Parameters.TryGetValue(QuestionParameterNames.AnswerDuration, out var parameter) && int.TryParse(parameter.SimpleValue, out var seconds) && seconds > 0
            ? AnswerTime + TimeSpan.FromSeconds(seconds)
            : AnswerTime;

    private static TimeSpan GetContentTime(Question question, MediaRules media) => question.TypeName == QuestionTypes.SecretNoQuestion
        ? TimeSpan.Zero
        : GetTime(QuestionSummary.GetBody(question), media) + GetTime(QuestionSummary.GetItems(question, QuestionParameterNames.Answer), media);

    /// <summary>
    /// Items are shown together until one of them requires to wait for its end. The game adds up times of joined items
    /// which have the same placement, different placements go on in parallel.
    /// </summary>
    private static TimeSpan GetTime(IReadOnlyList<ContentItem> items, MediaRules media)
    {
        var total = TimeSpan.Zero;
        var group = new Dictionary<string, TimeSpan>();

        foreach (var item in items)
        {
            group[item.Placement] = group.GetValueOrDefault(item.Placement) + GetTime(item, media);

            if (item.WaitForFinish)
            {
                total += group.Values.Max();
                group.Clear();
            }
        }

        return total + group.Values.DefaultIfEmpty().Max();
    }

    private static TimeSpan GetTime(ContentItem item, MediaRules media)
    {
        if (item.Duration > TimeSpan.Zero)
        {
            return item.Duration;
        }

        switch (item.Type)
        {
            case ContentTypes.Text:
                return TimeSpan.FromSeconds(item.Value.Length / ReadingSpeed);

            case ContentTypes.Audio:
            case ContentTypes.Video:
                var duration = media.FindFile(item) is { } file ? media.GetDuration(file) : null;
                return duration is { } value && value < MaxMediaTime ? value : MaxMediaTime;

            default:
                return ImageTime;
        }
    }
}
