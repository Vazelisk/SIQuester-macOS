using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Replace;

/// <summary>
/// Enumerates editable texts of package items.
/// </summary>
/// <remarks>
/// Technical values are never returned: labels of right options, numbers, points, links to authors and sources, names of media files.
/// </remarks>
internal static class PackageTexts
{
    /// <summary>
    /// Enumerates texts of the package and all its items.
    /// </summary>
    public static IEnumerable<PackageText> Enumerate(PackageViewModel package, PackageTextKinds kinds)
    {
        foreach (var text in EnumerateOwn(package, kinds))
        {
            yield return text;
        }

        foreach (var round in package.Rounds)
        {
            foreach (var text in EnumerateOwn(round, kinds))
            {
                yield return text;
            }

            foreach (var theme in round.Themes)
            {
                foreach (var text in EnumerateOwn(theme, kinds))
                {
                    yield return text;
                }

                foreach (var question in theme.Questions)
                {
                    foreach (var text in EnumerateOwn(question, kinds))
                    {
                        yield return text;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Enumerates texts of the item itself, without its children.
    /// </summary>
    public static IEnumerable<PackageText> EnumerateOwn(IItemViewModel item, PackageTextKinds kinds)
    {
        if (kinds.HasFlag(PackageTextKinds.Names) && item is not QuestionViewModel)
        {
            var model = item.GetModel();

            yield return new PackageText(item, PackageTextKinds.Names, GetNameTitle(item), () => model.Name, value => model.Name = value);
        }

        if (item is QuestionViewModel question)
        {
            foreach (var text in EnumerateQuestion(question, kinds))
            {
                yield return text;
            }
        }

        foreach (var text in EnumerateInfo(item, kinds))
        {
            yield return text;
        }
    }

    /// <summary>
    /// Are right and wrong answers of the question usual texts. Otherwise they contain an option label, a number or a point.
    /// </summary>
    public static bool HasTextAnswers(string answerType) => answerType is not (
        StepParameterValues.SetAnswerTypeType_Select
        or StepParameterValues.SetAnswerTypeType_Number
        or StepParameterValues.SetAnswerTypeType_Point
        or StepParameterValues.SetAnswerTypeType_ManagedByClient);

    private static string GetNameTitle(IItemViewModel item) => item switch
    {
        PackageViewModel => Loc.T("Название пакета", "Package name"),
        RoundViewModel => Loc.T("Название раунда", "Round name"),
        _ => Loc.T("Название темы", "Theme name")
    };

    private static IEnumerable<PackageText> EnumerateQuestion(QuestionViewModel question, PackageTextKinds kinds)
    {
        foreach (var (key, parameter) in question.Parameters)
        {
            if (key == QuestionParameterNames.Theme && parameter.Model.Type == StepParameterTypes.Simple)
            {
                if (kinds.HasFlag(PackageTextKinds.Names))
                {
                    var model = parameter.Model;

                    yield return new PackageText(
                        question,
                        PackageTextKinds.Names,
                        Loc.T("Тема секрета", "Secret theme"),
                        () => model.SimpleValue,
                        value => model.SimpleValue = value);
                }
            }
            else if (parameter.ContentValue != null)
            {
                var isAnswer = key == QuestionParameterNames.Answer;
                var kind = isAnswer ? PackageTextKinds.Answers : PackageTextKinds.Questions;
                var title = isAnswer ? Loc.T("Сложный ответ", "Complex answer") : VmResources.QText;

                foreach (var text in EnumerateContent(question, parameter.ContentValue, kind, title, kinds))
                {
                    yield return text;
                }
            }
            else if (parameter.GroupValue != null)
            {
                foreach (var (label, option) in parameter.GroupValue)
                {
                    if (option.ContentValue == null)
                    {
                        continue;
                    }

                    foreach (var text in EnumerateContent(
                        question,
                        option.ContentValue,
                        PackageTextKinds.Answers,
                        $"{Loc.T("Вариант", "Option")} {label}",
                        kinds))
                    {
                        yield return text;
                    }
                }
            }
        }

        if (kinds.HasFlag(PackageTextKinds.Answers) && HasTextAnswers(question.Parameters.AnswerType))
        {
            foreach (var text in EnumerateList(question, question.Right, PackageTextKinds.Answers, VmResources.RightAnswer))
            {
                yield return text;
            }

            foreach (var text in EnumerateList(question, question.Wrong, PackageTextKinds.Answers, Loc.T("Неправильный ответ", "Wrong answer")))
            {
                yield return text;
            }
        }
    }

    private static IEnumerable<PackageText> EnumerateContent(
        QuestionViewModel question,
        ContentItemsViewModel content,
        PackageTextKinds kind,
        string title,
        PackageTextKinds kinds)
    {
        if (!kinds.HasFlag(kind))
        {
            yield break;
        }

        foreach (var item in content)
        {
            var model = item.Model;

            if (model.Type == ContentTypes.Text && !model.IsRef)
            {
                yield return new PackageText(question, kind, title, () => model.Value, value => model.Value = value) { ContentItem = item };
            }
        }
    }

    private static IEnumerable<PackageText> EnumerateInfo(IItemViewModel item, PackageTextKinds kinds)
    {
        if (kinds.HasFlag(PackageTextKinds.Sources))
        {
            var package = GetPackage(item);

            foreach (var text in EnumerateList(item, item.Info.Authors, PackageTextKinds.Sources, VmResources.Author, author => IsLink(author, package?.Global.Authors)))
            {
                yield return text;
            }

            foreach (var text in EnumerateList(item, item.Info.Sources, PackageTextKinds.Sources, VmResources.Source, source => IsLink(source, package?.Global.Sources)))
            {
                yield return text;
            }
        }

        if (kinds.HasFlag(PackageTextKinds.Comments))
        {
            var info = item.Info;

            if (info.Comments.Text.Length > 0)
            {
                yield return new PackageText(
                    item,
                    PackageTextKinds.Comments,
                    VmResources.Comment,
                    () => info.Comments.Text,
                    value => info.Comments.Text = value);
            }

            if (info.ShowmanComments.HasValue)
            {
                yield return new PackageText(
                    item,
                    PackageTextKinds.Comments,
                    Loc.T("Комментарий ведущему", "Showman comment"),
                    () => info.ShowmanComments.Text,
                    value => info.ShowmanComments.Text = value);
            }
        }
    }

    private static Package? GetPackage(IItemViewModel item)
    {
        var root = item;

        while (root.Owner != null)
        {
            root = root.Owner;
        }

        return root.GetModel() as Package;
    }

    /// <summary>
    /// Enumerates items of a list.
    /// </summary>
    /// <param name="item">Package item which contains the list.</param>
    /// <param name="list">List.</param>
    /// <param name="kind">Text kind.</param>
    /// <param name="title">Text title.</param>
    /// <param name="isTechnical">Selects values which must not be changed.</param>
    private static IEnumerable<PackageText> EnumerateList(
        IItemViewModel item,
        ItemsViewModel<string> list,
        PackageTextKinds kind,
        string title,
        Func<string, bool>? isTechnical = null)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var index = i;

            if (isTechnical?.Invoke(list[index]) == true)
            {
                continue;
            }

            yield return new PackageText(
                item,
                kind,
                title,
                () => index < list.Count ? list[index] : "",
                value =>
                {
                    if (index < list.Count)
                    {
                        list[index] = value;
                    }
                });
        }
    }

    /// <summary>
    /// Is the author or the source a link to a card of the package: "@id" or "@id#text".
    /// </summary>
    /// <remarks>
    /// Other texts which start with "@" are usual nicknames. Identifiers created by the editor are recognized even when the card has been removed.
    /// </remarks>
    internal static bool IsLink(string value, IEnumerable<IdOwner>? cards) =>
        TryGetLinkId(value) is { } id && (Guid.TryParse(id, out _) || cards?.Any(card => card.Id == id) == true);

    /// <summary>
    /// Gets an identifier of a card from a text which looks like a link to it.
    /// </summary>
    internal static string? TryGetLinkId(string value) => value.Length > 1 && value[0] == '@' ? value[1..].Split('#')[0] : null;
}
