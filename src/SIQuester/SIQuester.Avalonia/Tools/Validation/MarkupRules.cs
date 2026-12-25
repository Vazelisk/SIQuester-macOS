using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Resources = SIQuester.Properties.Resources;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Rules for the package markup (content.xml). Every rule has a stable identifier.
/// </summary>
/// <remarks>
/// The game reads packages by the original version of the library. It has defects which do not exist in this editor,
/// so packages created by other programs can look correct here and lose questions in the game.
/// </remarks>
internal sealed partial class MarkupRules
{
    /// <summary>
    /// First version of the current format. Older packages are converted when they are opened.
    /// </summary>
    private const double CurrentVersion = 5.0;

    private static readonly string[] Empty = [];

    /// <summary>
    /// Known elements: allowed attributes and children.
    /// </summary>
    private static readonly Dictionary<string, (string[] Attributes, string[] Children)> Schema = new()
    {
        ["package"] = (
            ["name", "version", "id", "restriction", "date", "publisher", "contactUri", "difficulty", "logo", "language"],
            ["tags", "global", "files", "info", "rounds"]),
        ["tags"] = (Empty, ["tag"]),
        ["global"] = (Empty, ["Authors", "Sources"]),
        ["Authors"] = (Empty, ["Author"]),
        ["Author"] = (["id"], ["Name", "SecondName", "Surname", "Country", "City"]),
        ["Sources"] = (Empty, ["Source"]),
        ["Source"] = (["id"], ["Author", "Title", "Year", "Publish", "City"]),
        ["files"] = (Empty, ["file"]),
        ["file"] = (["name", "hash"], Empty),
        ["info"] = (Empty, ["authors", "sources", "comments", "showmanComments", "extension"]),
        ["extension"] = (Empty, Empty),
        ["authors"] = (Empty, ["author"]),
        ["sources"] = (Empty, ["source"]),
        ["rounds"] = (Empty, ["round"]),
        ["round"] = (["name", "type"], ["info", "themes"]),
        ["themes"] = (Empty, ["theme"]),
        ["theme"] = (["name"], ["info", "questions"]),
        ["questions"] = (Empty, ["question"]),
        ["question"] = (["price", "type"], ["info", "script", "params", "right", "wrong", "type", "scenario"]),
        ["script"] = (Empty, ["step"]),
        ["step"] = (["type"], ["param", "type"]),
        ["params"] = (Empty, ["param"]),
        ["param"] = (["name", "type", "isRef"], ["item", "param", "numberSet"]),
        ["item"] = (["type", "isRef", "placement", "duration", "waitForFinish"], Empty),
        ["numberSet"] = (["minimum", "maximum", "step"], Empty),
        ["right"] = (Empty, ["answer"]),
        ["wrong"] = (Empty, ["answer"]),
        ["type"] = (["name"], ["param"]),
        ["scenario"] = (Empty, ["atom"]),
        ["atom"] = (["type", "time"], Empty),
    };

    private readonly XElement _package;
    private readonly double _version;

    private MarkupRules(XElement package, double version)
    {
        _package = package;
        _version = version;
    }

    /// <summary>
    /// Checks the markup.
    /// </summary>
    /// <param name="document">Markup with preserved spaces.</param>
    /// <param name="loaded">Package loaded from the same markup or null if it cannot be loaded.</param>
    public static IReadOnlyList<Finding> Check(XDocument document, Package? loaded)
    {
        // The library accepts any wrapping element
        var package = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "package");

        if (package == null)
        {
            return [new Finding("X12", Severity.Error, Loc.T("Ошибка разметки пакета: нет элемента package", "Error in the package markup: there is no package element")) { Area = FindingArea.File }];
        }

        var version = double.TryParse(GetAttribute(package, "version"), NumberStyles.Any, CultureInfo.InvariantCulture, out var number) ? number : CurrentVersion;
        var rules = new MarkupRules(package, version);

        return version > CurrentVersion
            ? [.. rules.CheckVersion()]
            :
            [
                .. CheckEncoding(document),
                .. rules.CheckCounts(loaded),
                .. rules.CheckOldFormat(),
                .. rules.CheckEmptyElements(),
                .. rules.CheckGlobal(),
                .. rules.CheckDurations(),
                .. rules.CheckFlags(),
                .. rules.CheckUnknownData(),
                .. rules.CheckNumberSets(),
                .. rules.CheckPrices(),
                .. rules.CheckYears()
            ];
    }

    #region Helpers

    private static string? GetAttribute(XElement element, string name) => element.Attribute(name)?.Value;

    private IEnumerable<XElement> Elements(params string[] names) => _package.DescendantsAndSelf().Where(element => names.Contains(element.Name.LocalName));

    private static XElement? GetOwner(XElement element, string name) => element.AncestorsAndSelf().FirstOrDefault(ancestor => ancestor.Name.LocalName == name);

    /// <summary>
    /// Creates a finding for the element. The place of the element is found by its position in the markup.
    /// </summary>
    private static Finding Find(XElement element, string ruleId, Severity severity, string message, string? details = null)
    {
        var finding = new Finding(ruleId, severity, message) { Details = details, Area = FindingArea.File };

        if (GetOwner(element, "round") is not { } round)
        {
            return finding;
        }

        var theme = GetOwner(element, "theme");
        var question = GetOwner(element, "question");
        var names = new[] { round, theme }.OfType<XElement>().Select(owner => GetAttribute(owner, "name")).Select(name => string.IsNullOrWhiteSpace(name) ? Resources.Empty : name);

        return finding with
        {
            Path = new ItemPath(GetIndex(round, "round"), theme == null ? -1 : GetIndex(theme, "theme"), question == null ? -1 : GetIndex(question, "question")),
            Group = string.Join(" › ", names),
            Element = question == null ? "" : GetAttribute(question, "price") ?? ""
        };

        static int GetIndex(XElement item, string name) => item.ElementsBeforeSelf().Count(other => other.Name.LocalName == name);
    }

    #endregion

    /// <summary>
    /// X01: the package has been created by a newer version of the editor.
    /// </summary>
    private IEnumerable<Finding> CheckVersion()
    {
        yield return Find(
            _package,
            "X01",
            Severity.Error,
            string.Format(VmResources.UnsupportedVersion, GetAttribute(_package, "version"), CurrentVersion.ToString("0.0", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// X00: the reader has skipped a part of the package.
    /// </summary>
    private IEnumerable<Finding> CheckCounts(Package? loaded)
    {
        if (loaded == null)
        {
            yield break;
        }

        var themes = loaded.Rounds.SelectMany(round => round.Themes).ToArray();
        var questions = themes.SelectMany(theme => theme.Questions).ToArray();

        var counts = new List<(string Title, int Expected, int Actual)>
        {
            (Loc.T("раундов", "rounds"), Elements("round").Count(), loaded.Rounds.Count),
            (Loc.T("тем", "themes"), Elements("theme").Count(), themes.Length),
            (Loc.T("вопросов", "questions"), Elements("question").Count(), questions.Length)
        };

        if (_version >= CurrentVersion)
        {
            // Content of scripts is not counted by the model
            counts.Add((
                Loc.T("элементов содержимого", "content items"),
                Elements("item").Count(item => GetOwner(item, "params") != null),
                questions.Sum(question => question.GetContent().Count())));
        }

        var lost = counts.Where(count => count.Expected != count.Actual).ToArray();

        if (lost.Length > 0)
        {
            yield return Find(
                _package,
                "X00",
                Severity.Error,
                Loc.T("Часть данных пакета не прочитана", "A part of the package data has not been read"),
                string.Join(
                    "; ",
                    lost.Select(count => Loc.T($"{count.Title} в файле — {count.Expected}, прочитано — {count.Actual}", $"{count.Title} in the file: {count.Expected}, read: {count.Actual}"))));
        }
    }

    /// <summary>
    /// X02: a package of the old format without its version. Its questions are not converted.
    /// </summary>
    private IEnumerable<Finding> CheckOldFormat()
    {
        if (_version >= CurrentVersion && Elements("scenario", "type").FirstOrDefault(element => element.Parent?.Name.LocalName == "question") is { } element)
        {
            yield return Find(
                element,
                "X02",
                Severity.Error,
                Loc.T("Не указана версия старого пакета: вопросы будут потеряны", "The version of the old package is not specified: questions will be lost"),
                Loc.T("Укажите в элементе package атрибут version=\"4\"", "Add attribute version=\"4\" to the package element"));
        }
    }

    /// <summary>
    /// X03: the editor knows old Windows encodings, and the game does not.
    /// </summary>
    private static IEnumerable<Finding> CheckEncoding(XDocument document)
    {
        if (document.Declaration?.Encoding is { Length: > 0 } encoding
            && !encoding.StartsWith("utf", StringComparison.OrdinalIgnoreCase)
            && !encoding.Equals("us-ascii", StringComparison.OrdinalIgnoreCase)
            && !encoding.Equals("iso-8859-1", StringComparison.OrdinalIgnoreCase))
        {
            yield return new Finding("X03", Severity.Error, Loc.T($"Игра не откроет пакет: его тексты записаны в кодировке {encoding}", $"The game will not open the package: its texts are written in the {encoding} encoding"))
            {
                Details = Loc.T("Откройте пакет и сохраните его", "Open the package and save it"),
                Area = FindingArea.File
            };
        }
    }

    /// <summary>
    /// X03: elements after which the game loses the following ones.
    /// </summary>
    private IEnumerable<Finding> CheckEmptyElements()
    {
        var element = Elements("round", "info", "global", "Authors", "Sources", "files", "script", "question", "step").FirstOrDefault(IsDangerous);

        if (element != null)
        {
            yield return Find(
                element,
                "X03",
                Severity.Error,
                Loc.T("Игра прочитает пакет не полностью", "The game will read only a part of the package"),
                Loc.T(
                    $"Откройте пакет и сохраните его. Сейчас теряются данные после элемента <{element.Name.LocalName}>",
                    $"Open the package and save it. Now data after element <{element.Name.LocalName}> is lost"));
        }

        // The reader of the game stays at the attribute of a round or a step, so it does not see that the element is empty.
        // It looks for the end of the step by the name of this attribute: the editor writes an empty "type" element there
        static bool IsDangerous(XElement element) => (element.Name.LocalName, element.Attribute("type") != null) switch
        {
            ("step", true) => element.Elements().LastOrDefault()?.Name.LocalName != "type",
            ("round", false) => false,
            _ => element.IsEmpty
        };
    }

    /// <summary>
    /// X04: the game skips the element which goes right after the list of authors and sources.
    /// </summary>
    private IEnumerable<Finding> CheckGlobal()
    {
        foreach (var global in Elements("global"))
        {
            // Lost file hashes do not affect anything
            if (global.NextNode is XElement next && next.Name.LocalName != "files")
            {
                yield return Find(
                    global,
                    "X04",
                    Severity.Error,
                    Loc.T("Игра прочитает пакет не полностью", "The game will read only a part of the package"),
                    Loc.T(
                        $"Откройте пакет и сохраните его. Сейчас теряется элемент <{next.Name.LocalName}>",
                        $"Open the package and save it. Now element <{next.Name.LocalName}> is lost"));
            }
        }
    }

    /// <summary>
    /// X06: wrong duration. A plain number is a number of days.
    /// </summary>
    private IEnumerable<Finding> CheckDurations()
    {
        foreach (var item in Elements("item"))
        {
            if (GetAttribute(item, "duration") is { } duration && !DurationRegex().IsMatch(duration))
            {
                yield return Find(
                    item,
                    "X06",
                    Severity.Warning,
                    Loc.T($"Неверная длительность «{duration}»", $"Wrong duration \"{duration}\""),
                    Loc.T("Правильная запись: 00:00:05", "The correct form is 00:00:05"));
            }
        }
    }

    [GeneratedRegex(@"^\s*\d\d:[0-5]\d:[0-5]\d(\.\d{1,7})?\s*$")]
    private static partial Regex DurationRegex();

    /// <summary>
    /// X07: wrong logical values. They are read as "false".
    /// </summary>
    private IEnumerable<Finding> CheckFlags()
    {
        foreach (var element in Elements("item", "param"))
        {
            foreach (var name in new[] { "isRef", "waitForFinish" })
            {
                if (GetAttribute(element, name) is { } value && !bool.TryParse(value, out _))
                {
                    yield return Find(element, "X07", Severity.Warning, Loc.T($"Неверное значение {name}=\"{value}\"", $"Wrong value {name}=\"{value}\""));
                }
            }
        }
    }

    /// <summary>
    /// X08: data which is not known to the editor and will be lost after saving.
    /// </summary>
    private IEnumerable<Finding> CheckUnknownData()
    {
        var unknown = new Dictionary<string, XElement>();
        AddUnknown(_package, unknown);

        foreach (var (name, element) in unknown)
        {
            yield return Find(element, "X08", Severity.Warning, Loc.T($"Данные {name} будут потеряны при сохранении", $"Data {name} will be lost after saving"));
        }
    }

    private static void AddUnknown(XElement element, Dictionary<string, XElement> unknown)
    {
        if (!Schema.TryGetValue(element.Name.LocalName, out var schema))
        {
            return; // Texts: tag, author, comments, answer
        }

        foreach (var attribute in element.Attributes())
        {
            // Namespaces are allowed everywhere
            if (!attribute.IsNamespaceDeclaration && attribute.Name.NamespaceName.Length == 0 && !schema.Attributes.Contains(attribute.Name.LocalName))
            {
                unknown.TryAdd($"{element.Name.LocalName}/@{attribute.Name.LocalName}", element);
            }
        }

        foreach (var child in element.Elements())
        {
            if (schema.Children.Contains(child.Name.LocalName))
            {
                AddUnknown(child, unknown);
            }
            else
            {
                unknown.TryAdd($"{element.Name.LocalName}/{child.Name.LocalName}", child);
            }
        }
    }

    /// <summary>
    /// X09: the price of a secret question is not set. The game loses the next parameter.
    /// </summary>
    private IEnumerable<Finding> CheckNumberSets()
    {
        foreach (var parameter in Elements("param").Where(parameter => GetAttribute(parameter, "type") == "numberSet"))
        {
            if (parameter.Elements().All(child => child.Name.LocalName != "numberSet"))
            {
                yield return Find(parameter, "X09", Severity.Error, Loc.T("Не задана стоимость секрета", "The price of the secret is not set"), Loc.T("Откройте пакет и сохраните его", "Open the package and save it"));
            }
        }
    }

    /// <summary>
    /// X11: the price is not a number. It becomes equal to zero.
    /// </summary>
    private IEnumerable<Finding> CheckPrices()
    {
        foreach (var question in Elements("question"))
        {
            var price = GetAttribute(question, "price");

            if (!int.TryParse(price, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                yield return Find(question, "X11", Severity.Error, Loc.T($"Неверная цена вопроса: «{price}»", $"Wrong question price: \"{price}\""), Loc.T("Она прочитана как 0", "It is read as 0"));
            }
        }
    }

    /// <summary>
    /// X12: the year of a source is not a number. Such a package cannot be opened.
    /// </summary>
    private IEnumerable<Finding> CheckYears()
    {
        foreach (var year in Elements("Year").Where(year => !int.TryParse(year.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            yield return Find(year, "X12", Severity.Error, Loc.T($"Ошибка разметки пакета: неверный год источника «{year.Value}»", $"Error in the package markup: wrong source year \"{year.Value}\""));
        }
    }
}
