using SIPackages;
using SIPackages.Core;
using SIPackages.Models;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Replace;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Rules for the package, rounds and themes. Every rule has a stable identifier.
/// </summary>
internal static class PackageRules
{
    /// <summary>
    /// Limits recommended by the package library. The game does not enforce them.
    /// </summary>
    private static readonly PackageLimits Limits = new();

    /// <summary>
    /// Package name which is replaced by the game: authors and comments of such a package are not shown.
    /// </summary>
    private const string RandomPackageName = "@{random}";

    public static IEnumerable<Finding> Check(ElementContext context) =>
    [
        .. CheckCommon(context),
        .. context switch
        {
            RoundContext round => CheckRound(round),
            ThemeContext theme => CheckTheme(theme),
            QuestionContext => [],
            _ => CheckPackage(context)
        }
    ];

    #region All elements

    private static IEnumerable<Finding> CheckCommon(ElementContext context) =>
    [
        .. CheckListLimits(context),
        .. CheckLinks(context),
        .. CheckNameFormat(context)
    ];

    /// <summary>
    /// P03: too many authors, sources or tags.
    /// </summary>
    private static IEnumerable<Finding> CheckListLimits(ElementContext context)
    {
        var lists = new List<(string Title, int Count)>
        {
            (VmResources.Authors, context.Owner.Info.Authors.Count),
            (VmResources.Sources, context.Owner.Info.Sources.Count)
        };

        if (context.Owner is Package package)
        {
            lists.Add((VmResources.Tags, package.Tags.Count));
        }

        foreach (var (title, count) in lists)
        {
            if (count > Limits.CollectionCount)
            {
                yield return context.Find(
                    "P03",
                    Severity.Warning,
                    Loc.T($"Слишком много значений: {title} — {count}", $"Too many values: {title} — {count}"),
                    GetLimitText(Limits.CollectionCount));
            }
        }
    }

    private static string GetLimitText(int limit) => Loc.T($"Рекомендуется не больше {limit}", $"The recommended maximum is {limit}");

    /// <summary>
    /// P08: links to authors and sources which do not exist. Players see such a link as is.
    /// </summary>
    private static IEnumerable<Finding> CheckLinks(ElementContext context)
    {
        var global = context.Snapshot.Package.Global;

        return FindBroken(context.Owner.Info.Authors, global.Authors).Concat(FindBroken(context.Owner.Info.Sources, global.Sources)).Select(link => context.Find(
            "P08",
            PackageTexts.IsLink(link, null) ? Severity.Warning : Severity.Info,
            Loc.T($"Не найден автор или источник {link}", $"Author or source {link} is not found"),
            PackageTexts.IsLink(link, null) ? null : Loc.T("Если это ник, всё в порядке", "If this is a nickname, everything is correct")));

        static IEnumerable<string> FindBroken(IEnumerable<string> values, IEnumerable<IdOwner> cards) =>
            values.Where(value => PackageTexts.TryGetLinkId(value) is { } id && cards.All(card => card.Id != id));
    }

    /// <summary>
    /// R05: line breaks inside names and very long names.
    /// </summary>
    private static IEnumerable<Finding> CheckNameFormat(ElementContext context)
    {
        if (context.Owner is Question)
        {
            yield break;
        }

        var name = context.Owner.Name;

        if (name.AsSpan().IndexOfAny('\r', '\n') > -1)
        {
            yield return context.Find(
                "R05",
                Severity.Error,
                Loc.T("Имя содержит перенос строки", "The name contains a line break"),
                Loc.T("Игра передаёт имена построчно, поэтому список тем станет неверным", "The game sends names line by line, so the list of themes becomes wrong"));
        }

        if (name.Length > Limits.TextLength)
        {
            yield return context.Find(
                "R05",
                Severity.Warning,
                Loc.T($"Слишком длинное имя: {name.Length} символов", $"The name is too long: {name.Length} characters"),
                GetLimitText(Limits.TextLength));
        }
    }

    #endregion

    #region Package

    private static IEnumerable<Finding> CheckPackage(ElementContext context) =>
    [
        .. CheckQuestionsExist(context),
        .. CheckPackageName(context),
        .. CheckAuthors(context),
        .. CheckId(context),
        .. CheckLogo(context),
        .. CheckDifficulty(context),
        .. CheckLanguage(context),
        .. CheckTags(context),
        .. CheckRoundCount(context)
    ];

    /// <summary>
    /// P01: there is nothing to play.
    /// </summary>
    private static IEnumerable<Finding> CheckQuestionsExist(ElementContext context)
    {
        if (!context.Snapshot.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Any(IsPlayable))
        {
            yield return context.Find("P01", Severity.Error, VmResources.ExportToSteamNoQuestions);
        }
    }

    private static bool IsPlayable(Question question) => question.Price != Question.InvalidPrice;

    /// <summary>
    /// P02: empty or reserved package name.
    /// </summary>
    private static IEnumerable<Finding> CheckPackageName(ElementContext context)
    {
        var name = context.Snapshot.Package.Name;

        if (string.IsNullOrWhiteSpace(name))
        {
            yield return context.Find("P02", Severity.Warning, Loc.T("Не указано имя пакета", "The package has no name"));
        }
        else if (name.Trim() == RandomPackageName)
        {
            yield return context.Find(
                "P02",
                Severity.Error,
                Loc.T("Имя пакета зарезервировано", "The package name is reserved"),
                Loc.T("Игра считает такой пакет случайным и не показывает его авторов и комментарии", "The game treats it as a random package and does not show its authors and comments"));
        }
    }

    /// <summary>
    /// P03: no authors.
    /// </summary>
    private static IEnumerable<Finding> CheckAuthors(ElementContext context)
    {
        if (context.Snapshot.Package.Info.Authors.All(string.IsNullOrWhiteSpace))
        {
            yield return context.Find("P03", Severity.Info, VmResources.NoAuthors);
        }
    }

    /// <summary>
    /// P04: no package identifier.
    /// </summary>
    private static IEnumerable<Finding> CheckId(ElementContext context)
    {
        var package = context.Snapshot.Package;

        if (string.IsNullOrWhiteSpace(package.ID))
        {
            yield return context.Find(
                "P04",
                Severity.Warning,
                Loc.T("У пакета нет идентификатора", "The package has no identifier"),
                Loc.T("По нему игра и библиотека отличают пакеты друг от друга", "The game and the library use it to distinguish packages"))
                with { Fix = new FindingFix(FixKind.CreateId, package) };
        }
    }

    /// <summary>
    /// P05: the logo does not exist.
    /// </summary>
    private static IEnumerable<Finding> CheckLogo(ElementContext context)
    {
        if (context.Snapshot.Package.LogoItem is not { } logo)
        {
            yield break;
        }

        var exists = logo.IsRef
            ? context.Snapshot.Files.Any(file => file.Category == CollectionNames.ImagesStorageName && file.Name == logo.Value)
            : Uri.TryCreate(logo.Value, UriKind.Absolute, out _);

        if (!exists)
        {
            yield return context.Find("P05", Severity.Warning, string.Format(VmResources.MissingLogoFile, logo.Value));
        }
    }

    /// <summary>
    /// P06: wrong difficulty.
    /// </summary>
    private static IEnumerable<Finding> CheckDifficulty(ElementContext context)
    {
        if (context.Snapshot.Package.Difficulty is < 0 or > 10)
        {
            yield return context.Find("P06", Severity.Warning, Loc.T("Сложность должна быть от 0 до 10", "The difficulty must be from 0 to 10"));
        }
    }

    /// <summary>
    /// P07: unknown language. The language is optional.
    /// </summary>
    private static IEnumerable<Finding> CheckLanguage(ElementContext context)
    {
        var language = context.Snapshot.Package.Language;

        if (!string.IsNullOrEmpty(language) && !OptionLists.Languages.ContainsKey(language))
        {
            yield return context.Find("P07", Severity.Warning, Loc.T($"Неизвестный язык пакета: {language}", $"Unknown package language: {language}"));
        }
    }

    /// <summary>
    /// P09: no tags.
    /// </summary>
    private static IEnumerable<Finding> CheckTags(ElementContext context)
    {
        if (context.Snapshot.Package.Tags.All(string.IsNullOrWhiteSpace))
        {
            yield return context.Find(
                "P09",
                Severity.Info,
                Loc.T("Не указаны теги", "There are no tags"),
                Loc.T("Теги помогают найти пакет в библиотеке", "Tags help to find the package in the library"));
        }
    }

    #endregion

    #region Rounds

    private static IEnumerable<Finding> CheckRound(RoundContext context) =>
    [
        .. CheckRoundName(context),
        .. CheckRoundType(context),
        .. CheckRoundIsPlayable(context),
        .. CheckThemeCount(context)
    ];

    /// <summary>
    /// R01: empty round name.
    /// </summary>
    private static IEnumerable<Finding> CheckRoundName(RoundContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Round.Name))
        {
            yield return context.Find("R01", Severity.Warning, VmResources.ExportToSteamEmptyRound);
        }
    }

    /// <summary>
    /// R02: unknown round type.
    /// </summary>
    private static IEnumerable<Finding> CheckRoundType(RoundContext context)
    {
        if (!OptionLists.RoundTypes.ContainsKey(context.Round.Type))
        {
            yield return context.Find("R02", Severity.Warning, Loc.T($"Неизвестный тип раунда: {context.Round.Type}", $"Unknown round type: {context.Round.Type}"));
        }
    }

    /// <summary>
    /// R03: the round has no questions.
    /// </summary>
    private static IEnumerable<Finding> CheckRoundIsPlayable(RoundContext context)
    {
        if (!context.Round.Themes.SelectMany(theme => theme.Questions).Any(IsPlayable))
        {
            yield return context.Find("R03", Severity.Warning, Loc.T("Раунд будет пропущен: нет вопросов", "The round will be skipped: it has no questions"));
        }
    }

    /// <summary>
    /// R04: too many rounds.
    /// </summary>
    private static IEnumerable<Finding> CheckRoundCount(ElementContext context) =>
        CheckCount(context, context.Snapshot.Package.Rounds.Count, Limits.RoundCount);

    /// <summary>
    /// R04: too many themes.
    /// </summary>
    private static IEnumerable<Finding> CheckThemeCount(RoundContext context) => CheckCount(context, context.Round.Themes.Count, Limits.ThemeCount);

    private static IEnumerable<Finding> CheckCount(ElementContext context, int count, int limit)
    {
        if (count > limit)
        {
            yield return context.Find(
                "R04",
                Severity.Warning,
                Loc.T($"Слишком много элементов: {count}", $"Too many items: {count}"),
                GetLimitText(limit));
        }
    }

    #endregion

    #region Themes

    private static IEnumerable<Finding> CheckTheme(ThemeContext context) =>
    [
        .. CheckThemeName(context),
        .. CheckThemeIsPlayable(context),
        .. CheckQuestionCount(context),
        .. CheckFinalTheme(context),
        .. CheckBrackets(context),
        .. CheckUnrecognizedText(context)
    ];

    /// <summary>
    /// T01: empty theme name. The final round ignores such themes.
    /// </summary>
    private static IEnumerable<Finding> CheckThemeName(ThemeContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Theme.Name))
        {
            var isFinal = context.Round.Type == RoundTypes.Final;

            yield return context.Find(
                "T01",
                isFinal ? Severity.Error : Severity.Warning,
                VmResources.ExportToSteamEmptyTheme,
                isFinal ? Loc.T("В финале такая тема не разыгрывается", "Such a theme is not played in the final") : null);
        }
    }

    /// <summary>
    /// T02: the theme has no questions. A round without questions is reported once.
    /// </summary>
    private static IEnumerable<Finding> CheckThemeIsPlayable(ThemeContext context)
    {
        if (!context.Theme.Questions.Any(IsPlayable) && context.Round.Themes.SelectMany(theme => theme.Questions).Any(IsPlayable))
        {
            yield return context.Find("T02", Severity.Warning, Loc.T("В теме нет вопросов", "The theme has no questions"));
        }
    }

    /// <summary>
    /// R04: too many questions.
    /// </summary>
    private static IEnumerable<Finding> CheckQuestionCount(ThemeContext context) => CheckCount(context, context.Theme.Questions.Count, Limits.QuestionCount);

    /// <summary>
    /// R06: only the first question of a theme is played in the final.
    /// </summary>
    private static IEnumerable<Finding> CheckFinalTheme(ThemeContext context)
    {
        if (context.Round.Type != RoundTypes.Final || context.Theme.Questions.Count == 0)
        {
            yield break;
        }

        var message = Loc.T("В финале играет только первый вопрос темы", "Only the first question of the theme is played in the final");

        if (!IsPlayable(context.Theme.Questions[0]))
        {
            yield return context.Find("R06", Severity.Error, Loc.T($"{message}, а он пустой", $"{message}, and it is empty"));
        }
        else if (context.Theme.Questions.Count > 1)
        {
            yield return context.Find("R06", Severity.Warning, message);
        }
    }

    /// <summary>
    /// T05: unbalanced brackets in the name or comments.
    /// </summary>
    private static IEnumerable<Finding> CheckBrackets(ThemeContext context)
    {
        foreach (var text in new[] { context.Theme.Name, context.Theme.Info.Comments.Text })
        {
            if (!text.ValidateTextBrackets())
            {
                yield return context.Find("T05", Severity.Warning, $"{VmResources.WrongBrackets}: {text}");
            }
        }
    }

    /// <summary>
    /// T06: a fragment which has not been recognized while importing a text.
    /// </summary>
    private static IEnumerable<Finding> CheckUnrecognizedText(ThemeContext context)
    {
        if (context.Theme.Info.Comments.Text.Contains(VmResources.Undefined, StringComparison.Ordinal))
        {
            yield return context.Find(
                "T06",
                Severity.Warning,
                VmResources.Unrecognized,
                Loc.T("Часть импортированного текста осталась в комментарии к теме", "A part of the imported text has been left in the theme comments"));
        }
    }

    #endregion
}
