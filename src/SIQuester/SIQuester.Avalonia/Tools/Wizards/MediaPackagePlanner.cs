using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Views.Workspaces;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Creates a package draft from groups of media files and a list of answers.
/// </summary>
internal static class MediaPackagePlanner
{
    /// <summary>
    /// Creates a draft. Files are not read, so the method is fast enough to be called after every change of options.
    /// </summary>
    /// <param name="groups">Files divided into questions.</param>
    /// <param name="answers">List of answers.</param>
    /// <param name="options">Package options.</param>
    /// <param name="sourceProblems">Problems found while files were being collected.</param>
    public static PackageDraft Build(IReadOnlyList<MediaGroup> groups, AnswerList answers, MediaPackageOptions options, params IReadOnlyList<WizardProblem> sourceProblems)
    {
        if (groups.Count == 0)
        {
            return PackageDraft.Empty;
        }

        var (matched, _) = AnswerMatcher.Match(
            groups,
            options.UseNamesAsAnswers ? GetAnswersFromNames(groups) : answers.Lines,
            options.UseNamesAsAnswers ? AnswerMatching.ByOrder : options.Matching);

        var media = new DraftMedia(groups.SelectMany(group => group.Files).Concat(groups.Select(group => group.Poster).Append(options.BackgroundSound).OfType<MediaFile>()));
        var source = new StructureSource();
        var questions = new List<DraftQuestion>();

        foreach (var item in matched.Where(item => item.Group != null || options.CreateWithoutFiles))
        {
            questions.Add(CreateQuestion(item, media, source, options));
        }

        var rounds = StructureBuilder.Build(questions, options.Structure, source);
        var problems = new DraftChecker(options.HasQualityControl, options.ReducePictures) { ExistingLength = options.ExistingLength };

        CheckAnswers(problems, matched, questions, options);
        CheckFiles(problems, questions, options);
        problems.CheckMedia(media);
        problems.CheckStructure(rounds);

        foreach (var problem in sourceProblems)
        {
            problems.Add(problem);
        }

        return new PackageDraft(rounds, media, problems.Problems);
    }

    /// <summary>
    /// Creates answers from names of folders and files.
    /// </summary>
    public static List<AnswerLine> GetAnswersFromNames(IReadOnlyList<MediaGroup> groups)
    {
        var titles = groups.Select(group => group.Title.Trim(' ', '_')).ToArray();
        var numbered = OrdinalPrefix.TrySplit(titles);

        return
        [
            .. titles.Select((title, index) => new AnswerLine
            {
                Line = index + 1,
                Answers = SplitTitle(numbered?[index].Text ?? title)
            })
        ];
    }

    /// <summary>
    /// Names of films are read like in the tool which takes frames from them: "Rio.2011.BDRip.1080p", "Рио _ RIO".
    /// </summary>
    private static IReadOnlyList<string> SplitTitle(string title) =>
        FilmTitle.IsComplex(title) ? FilmTitle.Parse($"{title}.jpg") : AnswerSplitter.Split(CleanTitle(title), false);

    private static string CleanTitle(string title) =>
        string.Join(' ', title.Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '-', '–', '—');

    #region Questions

    private static DraftQuestion CreateQuestion(MatchedQuestion item, DraftMedia media, StructureSource source, MediaPackageOptions options)
    {
        var (number, group, answer) = item;
        var model = new Question();

        QuestionFactory.SetType(model, options.QuestionType);

        var files = group == null ? [] : options.ReverseFrames ? Enumerable.Reverse(group.Files).ToList() : group.Files;
        var lastPicture = options.AnswerPicture == AnswerPicture.None ? null : files.LastOrDefault(file => file.ContentType == ContentTypes.Image);
        var answerPicture = group?.Poster ?? lastPicture;

        // The only picture cannot be taken away from the question
        if (options.AnswerPicture == AnswerPicture.LastFrameOnly && answerPicture != null && answerPicture != group?.Poster && files.Count > 1)
        {
            files = [.. files.Where(file => file != answerPicture)];
        }

        model.Parameters[QuestionParameterNames.Question] = QuestionFactory.CreateContent(CreateContent(files, answer?.Question, media, options));

        if (answerPicture != null)
        {
            model.Parameters[QuestionParameterNames.Answer] = QuestionFactory.CreateContent([QuestionFactory.CreateFile(media.Add(answerPicture))]);
        }

        if (options.AnswerSeconds > 0)
        {
            model.Parameters[QuestionParameterNames.AnswerDuration] = QuestionFactory.CreateSimple(options.AnswerSeconds);
        }

        model.Right.AddRange(answer is { Answers.Count: > 0 } ? answer.Answers : [""]);
        model.Wrong.AddRange(answer?.WrongAnswers ?? []);
        model.Info.Comments.Text = answer?.Comment ?? "";
        AddIfExists(model.Info.Authors, answer?.Author);
        AddIfExists(model.Info.Sources, answer?.Source);

        var roundName = answer?.Round ?? group?.RoundFolder;
        var themeName = answer?.Theme ?? group?.ThemeFolder;
        var themeKey = themeName == null ? null : $"{roundName}\n{themeName}"; // Names cannot contain line breaks

        if (themeKey != null)
        {
            source.Themes.TryAdd(themeKey, new Theme { Name = themeName! });
        }

        if (answer?.Price is { } price)
        {
            model.Price = price;
        }

        return new DraftQuestion(model)
        {
            Number = number,
            AnswerLine = options.UseNamesAsAnswers ? 0 : answer?.Line ?? number,
            RoundKey = roundName,
            ThemeKey = themeKey,
            HasOwnPrice = answer?.Price != null,
            Source = group,
            IsPlaceholder = group == null && answer?.Question == null
        };
    }

    private static void AddIfExists(List<string> items, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            items.AddRange(AnswerSplitter.Split(value, false));
        }
    }

    private static List<ContentItem> CreateContent(IReadOnlyList<MediaFile> files, string? ownText, DraftMedia media, MediaPackageOptions options)
    {
        var result = new List<ContentItem>();
        var text = (ownText ?? options.QuestionText).Trim();

        if (files.Count == 0)
        {
            result.Add(QuestionFactory.CreateText(ownText ?? options.MissingFilesText));
            return result;
        }

        var frameDuration = GetFrameDuration(files, options);
        var isImageFirst = files[0].ContentType == ContentTypes.Image;

        // Items joined with a picture last as long as this picture.
        // Without a duration the game would show the first picture until the sound finishes (up to 2 minutes)
        var joinedDuration = frameDuration > TimeSpan.Zero ? frameDuration : TimeSpan.FromSeconds(5);

        if (text.Length > 0)
        {
            var textItem = QuestionFactory.CreateText(text);
            result.Add(textItem);

            if (options.QuestionTextMode == QuestionTextMode.Spoken)
            {
                textItem.Placement = ContentPlacements.Replic;
                textItem.WaitForFinish = false;
                textItem.Duration = isImageFirst ? joinedDuration : TimeSpan.Zero;
            }
        }

        if (options.BackgroundSound != null && isImageFirst)
        {
            var sound = QuestionFactory.CreateFile(media.Add(options.BackgroundSound), joinedDuration);
            sound.WaitForFinish = false;
            result.Add(sound);
        }

        result.AddRange(files.Select(file => QuestionFactory.CreateFile(media.Add(file), file.ContentType == ContentTypes.Image ? frameDuration : TimeSpan.Zero)));
        return result;
    }

    private static TimeSpan GetFrameDuration(IReadOnlyList<MediaFile> files, MediaPackageOptions options)
    {
        if (options.TotalDuration is not { } total)
        {
            return options.FrameDuration;
        }

        var count = Math.Max(1, files.Count(file => file.ContentType == ContentTypes.Image));
        return TimeSpan.FromSeconds(Math.Max(0.1, Math.Round(total.TotalSeconds / count, 1)));
    }

    #endregion

    #region Checks

    private static void CheckAnswers(DraftChecker problems, IReadOnlyList<MatchedQuestion> matched, List<DraftQuestion> questions, MediaPackageOptions options)
    {
        var withoutAnswer = questions.Where(question => !question.HasAnswer).ToArray();

        foreach (var question in withoutAnswer)
        {
            question.Problems.Add(new WizardProblem(ProblemSeverity.Warning, Loc.T("Нет ответа", "No answer"), question));
        }

        if (withoutAnswer.Length > 0)
        {
            problems.Add(
                ProblemSeverity.Warning,
                Loc.T(
                    $"Нет ответа: {CountText.Questions(withoutAnswer.Length)} (№ {WizardText.Join(withoutAnswer.Select(question => question.Number).ToArray())})",
                    $"No answer: {CountText.Questions(withoutAnswer.Length)} (No. {WizardText.Join(withoutAnswer.Select(question => question.Number).ToArray())})"),
                withoutAnswer[0]);
        }

        if (!options.CreateWithoutFiles && matched.Where(item => item.Group == null).ToArray() is { Length: > 0 } unused)
        {
            problems.Add(
                ProblemSeverity.Warning,
                Loc.T(
                    $"Нет файлов, ответы не использованы: {WizardText.Join(unused.Select(GetAnswerName).ToArray(), 4)}",
                    $"No files, answers are not used: {WizardText.Join(unused.Select(GetAnswerName).ToArray(), 4)}"));
        }

        var repeated = questions
            .Where(question => question.Model.Right[0].Length > 0)
            .GroupBy(question => question.Model.Right[0], StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1);

        foreach (var group in repeated)
        {
            problems.Add(
                ProblemSeverity.Warning,
                Loc.T(
                    $"Ответ «{group.Key}» повторяется: № {WizardText.Join(group.Select(question => question.Number).ToArray())}",
                    $"Answer \"{group.Key}\" is repeated: No. {WizardText.Join(group.Select(question => question.Number).ToArray())}"),
                group.Last());
        }

        static string GetAnswerName(MatchedQuestion item) => $"{item.Number}. {item.Answer?.Answers.FirstOrDefault()}".TrimEnd();
    }

    private static void CheckFiles(DraftChecker problems, List<DraftQuestion> questions, MediaPackageOptions options)
    {
        var withoutFiles = questions.Where(question => question.IsPlaceholder).ToArray();

        foreach (var question in withoutFiles)
        {
            question.Problems.Add(new WizardProblem(ProblemSeverity.Warning, Loc.T("Нет файлов", "No files"), question));
        }

        if (withoutFiles.Length > 0)
        {
            problems.Add(
                ProblemSeverity.Warning,
                Loc.T(
                    $"Нет файлов: {CountText.Questions(withoutFiles.Length)} (№ {WizardText.Join(withoutFiles.Select(question => question.Number).ToArray())}). Вместо них будет текст «{options.MissingFilesText}»",
                    $"No files: {CountText.Questions(withoutFiles.Length)} (No. {WizardText.Join(withoutFiles.Select(question => question.Number).ToArray())}). The text \"{options.MissingFilesText}\" will be shown instead"),
                withoutFiles[0]);
        }

        var groups = questions.Select(question => question.Source).OfType<MediaGroup>().ToArray();
        var usualCount = QuestionGrouper.GetUsualCount(groups);
        var withoutPoster = questions.Where(question => question.Source is { Poster: null }).ToArray();

        if (withoutPoster.Length > 0 && withoutPoster.Length < groups.Length)
        {
            var numbers = WizardText.Join(withoutPoster.Select(question => question.Number).ToArray());
            problems.Add(ProblemSeverity.Warning, Loc.T($"Нет постера: {CountText.Questions(withoutPoster.Length)} (№ {numbers})", $"No poster: {CountText.Questions(withoutPoster.Length)} (No. {numbers})"), withoutPoster[0]);
        }

        // When questions have different numbers of files it is not a mistake
        if (groups.Count(group => group.Files.Count == usualCount) * 2 <= groups.Length)
        {
            return;
        }

        foreach (var question in questions.Where(question => question.Source != null && question.Source.Files.Count != usualCount))
        {
            var count = question.Source!.Files.Count;

            var problem = new WizardProblem(
                ProblemSeverity.Warning,
                Loc.T(
                    $"Вопрос {question.Number} («{question.Source.Title}»): {WizardText.Files(count)}, а в остальных {usualCount}",
                    $"Question {question.Number} (\"{question.Source.Title}\"): {WizardText.Files(count)}, others have {usualCount}"),
                question);

            question.Problems.Add(problem);
            problems.Add(problem);
        }
    }

    #endregion
}
