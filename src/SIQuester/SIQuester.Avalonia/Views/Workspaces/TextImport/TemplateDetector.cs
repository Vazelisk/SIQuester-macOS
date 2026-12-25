using System.Text.RegularExpressions;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Finds templates of a text automatically.
/// </summary>
/// <remarks>
/// The original editor compares random questions with each other, which gives different and often wrong results.
/// Here usual marks are searched ("Ответ:", "Тема:", "Источник:"…), and several supposed templates are tried on the text.
/// </remarks>
internal static partial class TemplateDetector
{
    /// <summary>
    /// Part of fragments which must contain a mark to consider it a part of the format.
    /// </summary>
    private const double RequiredShare = 0.5;

    /// <summary>
    /// Maximum number of question formats in one text.
    /// </summary>
    private const int MaximumVariantCount = 3;

    /// <summary>
    /// Maximum number of different marks of one kind: "Источник:", "Источники:".
    /// </summary>
    private const int MaximumMarkCount = 3;

    /// <summary>
    /// Finds templates.
    /// </summary>
    /// <param name="groups">Fragments. The first group contains the header of the text.</param>
    /// <param name="isStandardLogic">Does an answer follow its question.</param>
    public static TemplateSet Detect(IReadOnlyList<IReadOnlyList<TextFragment>> groups, bool isStandardLogic)
    {
        var questionGroups = groups.Where((_, index) => index > 0 && !FragmentReader.IsAnswerGroup(isStandardLogic, index)).ToArray();
        var answerGroups = groups.Where((_, index) => FragmentReader.IsAnswerGroup(isStandardLogic, index)).ToArray();

        var variants = new Dictionary<TemplateKind, IReadOnlyList<string>>
        {
            [TemplateKind.Package] = [TemplateSet.Object(TextObjects.PackageText)],
        };

        if (isStandardLogic)
        {
            variants[TemplateKind.Question] = DetectVariants(questionGroups, CreateQuestionTemplate);
            return DetectHeaders(groups, variants, isStandardLogic, groups.Skip(1).SkipLast(1));
        }

        variants[TemplateKind.Question] = DetectVariants(questionGroups, (texts, _) => GetHead(texts) + TemplateSet.Object(TextObjects.Question));
        variants[TemplateKind.Separator] = DetectSeparator(questionGroups);
        variants[TemplateKind.Answer] = DetectVariants(answerGroups, (texts, all) => GetHead(texts) + TemplateSet.Object(TextObjects.Answer) + GetTails(texts, all));

        return DetectHeaders(groups, variants, isStandardLogic, answerGroups.SkipLast(1));
    }

    /// <summary>
    /// Do groups of questions and groups of answers alternate in the text.
    /// </summary>
    public static bool HasSeparateAnswers(IReadOnlyList<IReadOnlyList<TextFragment>> groups)
    {
        var count = groups.Count - 1;

        if (count < 2 || count % 2 != 0)
        {
            return false;
        }

        var pairs = Enumerable.Range(0, count / 2).Select(index => (Questions: groups[index * 2 + 1], Answers: groups[index * 2 + 2])).ToArray();

        return pairs.All(pair => pair.Questions.Count == pair.Answers.Count)
            && pairs.Count(pair => AnswersHeaderPattern().IsMatch(pair.Questions[^1].Text)) >= pairs.Length * RequiredShare;
    }

    #region Questions

    /// <summary>
    /// Finds the main format, then the formats of fragments which do not correspond to it.
    /// </summary>
    /// <param name="groups">Fragments.</param>
    /// <param name="createTemplate">Creates a template by fragments of one format and by all fragments.</param>
    private static List<string> DetectVariants(
        IReadOnlyList<IReadOnlyList<TextFragment>> groups,
        Func<IReadOnlyList<string>, IReadOnlyList<string>, string> createTemplate)
    {
        // The last fragment of a group contains the header of the next theme
        var texts = groups.SelectMany(group => group.Count > 1 ? group.SkipLast(1) : group).Select(fragment => fragment.Text).ToArray();
        var allTexts = groups.SelectMany(group => group).Select(fragment => fragment.Text).ToArray();
        var result = new List<string>();

        while (texts.Length > 0 && result.Count < MaximumVariantCount)
        {
            var template = createTemplate(texts, allTexts);

            if (result.Contains(template))
            {
                break;
            }

            result.Add(template);
            var pattern = new FragmentPattern(new PatternPart([TemplateNotation.Parse(template, TextObjects.Get(TemplateKind.Question))]));
            var rest = texts.Where(text => !pattern.Match(text).IsSuccess).ToArray();

            if (rest.Length == texts.Length && result.Count > 1)
            {
                result.RemoveAt(result.Count - 1); // The template is useless
                break;
            }

            texts = rest;
        }

        return result;
    }

    private static string CreateQuestionTemplate(IReadOnlyList<string> texts, IReadOnlyList<string> allTexts) =>
        GetHead(texts) + GetBody(texts) + GetTails(texts, allTexts);

    /// <summary>
    /// Gets the template of a number: "10. ", "10) ", "10 баллов" etc.
    /// </summary>
    private static string GetHead(IReadOnlyList<string> texts)
    {
        var matches = texts.Select(text => HeadPattern().Match(text)).Where(match => match.Success).ToArray();
        var mark = GetMostFrequent(matches.Select(match => match.Groups["mark"].Value.Trim()));
        var isSeparateLine = matches.Count(match => match.Groups["text"].Length == 0) > matches.Length * RequiredShare;
        var space = mark.Length > 0 && char.IsLetter(mark[0]) ? " " : "";

        return $"\n{TemplateSet.Object(TextObjects.Price)}{space}{TemplateNotation.Escape(mark)}{(isSeparateLine ? "\n" : " ")}";
    }

    /// <summary>
    /// Gets the template of a question and its answer.
    /// </summary>
    private static string GetBody(IReadOnlyList<string> texts)
    {
        var questionMark = FindMark(texts, QuestionPattern()) is { } mark ? TemplateNotation.Escape(mark) + " " : "";
        var question = questionMark + TemplateSet.Object(TextObjects.Question);
        var answer = TemplateSet.Object(TextObjects.Answer);

        if (FindMark(texts, AnswerLinePattern()) is { } lineMark)
        {
            return $"{question}\n{TemplateNotation.Escape(lineMark)} {answer}";
        }

        if (FindMark(texts, AnswerInlinePattern()) is { } inlineMark)
        {
            return $"{question} {TemplateNotation.Escape(inlineMark)} {answer}";
        }

        if (texts.Count(text => BracketsPattern().IsMatch(text)) > texts.Count * RequiredShare)
        {
            return $"{question} ({answer})";
        }

        return FindMark(texts, SeparatorPattern()) is { } separator
            ? $"{question} {separator} {answer}"
            : $"{question}\n{answer}"; // The answer is written on the last line
    }

    /// <summary>
    /// Gets optional fragments after the answer: comments, sources, authors, additional answers.
    /// </summary>
    /// <remarks>
    /// "Автор" in the last fragment of a group is usually the author of the next theme, so only other fragments are used for it.
    /// </remarks>
    private static string GetTails(IReadOnlyList<string> texts, IReadOnlyList<string> allTexts) => string.Concat(
        GetTails(allTexts, AcceptPattern(), TextObjects.Accept),
        GetTails(allTexts, CommentPattern(), TextObjects.QuestionComment),
        GetTails(allTexts, SourcePattern(), TextObjects.QuestionSource),
        GetTails(texts, AuthorPattern(), TextObjects.QuestionAuthor));

    private static string GetTails(IReadOnlyList<string> texts, Regex pattern, TextObject item) => string.Concat(texts
        .SelectMany(text => pattern.Matches(text))
        .Select(match => match.Groups["mark"].Value.Trim())
        .GroupBy(mark => mark, StringComparer.CurrentCultureIgnoreCase)
        .OrderByDescending(group => group.Count())
        .Take(MaximumMarkCount)
        .Select(group => $"[\n{TemplateNotation.Escape(group.Key)} {TemplateSet.Object(item)}]"));

    /// <summary>
    /// Gets the most frequent mark if there are enough fragments with it.
    /// </summary>
    private static string? FindMark(IReadOnlyList<string> texts, Regex pattern)
    {
        var marks = texts.Select(text => pattern.Match(text)).Where(match => match.Success).Select(match => match.Groups["mark"].Value.Trim()).ToArray();
        return marks.Length > 0 && marks.Length >= texts.Count * RequiredShare ? GetMostFrequent(marks) : null;
    }

    private static string GetMostFrequent(IEnumerable<string> values) => values
        .GroupBy(value => value, StringComparer.CurrentCultureIgnoreCase)
        .OrderByDescending(group => group.Count())
        .Select(group => group.Key)
        .FirstOrDefault("");

    private static string[] DetectSeparator(IReadOnlyList<IReadOnlyList<TextFragment>> questionGroups)
    {
        var lines = questionGroups
            .Select(group => AnswersHeaderPattern().Match(group[^1].Text))
            .Where(match => match.Success)
            .Select(match => match.Groups["mark"].Value.Trim())
            .ToArray();

        return lines.Length > 0 ? [$"\n{TemplateNotation.Escape(GetMostFrequent(lines))}"] : [];
    }

    #endregion

    #region Themes and rounds

    /// <summary>
    /// Chooses templates of themes and rounds which suit the largest number of headers.
    /// </summary>
    private static TemplateSet DetectHeaders(
        IReadOnlyList<IReadOnlyList<TextFragment>> groups,
        Dictionary<TemplateKind, IReadOnlyList<string>> variants,
        bool isStandardLogic,
        IEnumerable<IReadOnlyList<TextFragment>> groupsBeforeThemes)
    {
        var headers = groupsBeforeThemes.Select(group => group[^1]).Prepend(groups[0][0]).Where(fragment => !string.IsNullOrWhiteSpace(fragment.Text)).ToArray();
        var texts = headers.Select(header => header.Text).ToArray();

        TemplateSet? best = null;
        var bestScore = -1;

        foreach (var round in GetRoundTemplates(texts))
        {
            foreach (var theme in GetThemeTemplates(texts))
            {
                var templates = new TemplateSet
                {
                    IsStandardLogic = isStandardLogic,
                    Variants = new Dictionary<TemplateKind, IReadOnlyList<string>>(variants)
                    {
                        [TemplateKind.Round] = round.Length > 0 ? [round] : [],
                        [TemplateKind.Theme] = theme.Length > 0 ? [theme] : [],
                    }
                };

                var reader = new FragmentReader(templates, groups.Count);
                var score = headers.Sum(header => reader.Read(header.Group, true, header.Text).Confidence);

                if (score > bestScore)
                {
                    best = templates;
                    bestScore = score;
                }
            }
        }

        return best!;
    }

    private static IEnumerable<string> GetRoundTemplates(IReadOnlyList<string> texts)
    {
        var round = TemplateSet.Object(TextObjects.Round);

        if (texts.Any(RoundPattern().IsMatch))
        {
            yield return $"\n\n{round}";
            yield return $"\n{round}";
        }
        else
        {
            yield return "";
        }
    }

    private static IEnumerable<string> GetThemeTemplates(IReadOnlyList<string> texts)
    {
        var theme = TemplateSet.Object(TextObjects.Theme);

        // "Автор: …" and "(…)" after the name of a theme
        var tails =
            GetTails([.. texts.Select(GetLastLine)], AuthorPattern(), TextObjects.ThemeAuthor)
            + (texts.Any(text => BracketsPattern().IsMatch(GetLastLine(text)) && GetLastLine(text).TrimStart().StartsWith('('))
                ? $"[\n({TemplateSet.Object(TextObjects.ThemeComment)})]"
                : "");

        // "Тема «Кино»"
        if (texts.Select(text => QuotedThemePattern().Match(text)).FirstOrDefault(match => match.Success) is { } quoted)
        {
            yield return $"\n{quoted.Groups["mark"].Value} {quoted.Groups["open"].Value}{theme}{quoted.Groups["close"].Value}{tails}";
        }

        var marks = texts.Select(text => ThemePattern().Match(text)).Where(match => match.Success).ToArray();

        if (marks.Length > 0)
        {
            var word = TemplateNotation.Escape(GetMostFrequent(marks.Select(match => match.Groups["mark"].Value)));
            var end = TemplateNotation.Escape(GetMostFrequent(marks.Select(match => match.Groups["end"].Value)));

            // "Тема: Кино", "Тема 1. Кино"
            yield return marks.Any(match => match.Groups["number"].Success)
                ? $"\n{word}{TemplateSet.Object(TextObjects.Trash)}{end} {theme}{tails}"
                : $"\n{word}{end} {theme}{tails}";
        }

        // "1. Кино"
        if (texts.Count(NumberedNamePattern().IsMatch) >= texts.Count * RequiredShare)
        {
            yield return $"\n\n{TemplateSet.Object(TextObjects.Trash)}. {theme}{tails}";
        }

        yield return $"\n\n{theme}{tails}";
        yield return $"\n{theme}{tails}";
        yield return "";
    }

    private static string GetLastLine(string text)
    {
        text = text.TrimEnd();
        return text[(text.LastIndexOf('\n') + 1)..].Insert(0, "\n");
    }

    #endregion

    #region Expressions

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^\s*[0-9]+(?<mark>(?:[^\S\n]*(?:балл\p{L}*|очк\p{L}*|points?))?[^\S\n]*[.):;\-–—]{0,2})[^\S\n]*(?<text>[^\n]*)", Options)]
    private static partial Regex HeadPattern();

    [GeneratedRegex(@"\n[^\S\n]*(?<mark>(?:(?:правильный[^\S\n]+)?ответы?|отв|о|answer|ans|a)[^\S\n]*[:.)\-–—])", Options)]
    private static partial Regex AnswerLinePattern();

    [GeneratedRegex(@"\s(?<mark>(?:ответ|отв|answer)[^\S\n]*[:.\-–—])", Options)]
    private static partial Regex AnswerInlinePattern();

    [GeneratedRegex(@"^\s*[0-9]+[^\n]*?\s(?<mark>(?:вопрос|question|в|q)[^\S\n]*[:.\-–—])", Options)]
    private static partial Regex QuestionPattern();

    [GeneratedRegex(@"\([^()\n]+\)\s*$", Options)]
    private static partial Regex BracketsPattern();

    /// <summary>
    /// "100 - Столица Франции - Париж": everything is written in one line.
    /// </summary>
    [GeneratedRegex(@"^\s*[0-9]+[^\S\n]*[^\s\p{L}0-9]{0,2}[^\S\n]*\S[^\n]*?[^\S\n](?<mark>[-–—=|])[^\S\n]+\S[^\n]*\s*$", Options)]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"\n[^\S\n]*(?<mark>комментари\p{L}*[^\S\n]*[:.\-–—]|comments?[^\S\n]*[:.\-–—])", Options)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"\n[^\S\n]*(?<mark>(?:источник\p{L}*|sources?)[^\S\n]*[:.\-–—])", Options)]
    private static partial Regex SourcePattern();

    [GeneratedRegex(@"\n[^\S\n]*(?<mark>(?:автор\p{L}*(?:[^\S\n]+вопроса)?|authors?)[^\S\n]*[:.\-–—])", Options)]
    private static partial Regex AuthorPattern();

    [GeneratedRegex(@"\n[^\S\n]*(?<mark>(?:зач[её]т|accept)[^\S\n]*[:.\-–—])", Options)]
    private static partial Regex AcceptPattern();

    [GeneratedRegex(@"(?:^|\n)[^\S\n]*(?<mark>тема|категория|theme|category)(?<number>[^\S\n]*(?:№[^\S\n]*)?[0-9IVX]+)?[^\S\n]*(?<end>[:.)\-–—])[^\S\n]*[^\s:.)\-–—]", Options)]
    private static partial Regex ThemePattern();

    [GeneratedRegex(@"(?:^|\n)[^\S\n]*(?<mark>тема|категория|theme|category)[^\S\n]*(?<open>[«""“„])[^\n«»""“”„]+(?<close>[»""”“])[^\S\n]*(?=\n|$)", Options)]
    private static partial Regex QuotedThemePattern();

    [GeneratedRegex(@"(?:^|\n)[^\S\n]*[0-9]{1,2}\.[^\S\n]*[^\s0-9][^\n]*\s*$", Options)]
    private static partial Regex NumberedNamePattern();

    [GeneratedRegex(@"(?:^|\n)(?=[^\n]{1,60}(?:\n|$))[^\n]*(?:раунд|(?<!\p{L})тур(?!\p{L})|финал|round|final)", Options)]
    private static partial Regex RoundPattern();

    [GeneratedRegex(@"\n[^\S\n]*(?<mark>(?:правильные[^\S\n]+)?ответы[^\n]*|answers[^\n]*)", Options)]
    private static partial Regex AnswersHeaderPattern();

    #endregion
}
