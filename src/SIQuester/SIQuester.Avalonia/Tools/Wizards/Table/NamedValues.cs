using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Properties;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Values which are stored in packages as keys and written in tables as names. Russian and English names are understood in any interface language.
/// </summary>
internal sealed partial class NamedValues
{
    private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

    private readonly List<(string Key, string Ru, string En)> _values = [];
    private readonly Dictionary<string, string> _keys = [];

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex Punctuation { get; }

    /// <summary>
    /// Question types.
    /// </summary>
    public static NamedValues QuestionTypes { get; } = new NamedValues()
        .Add(SIPackages.Core.QuestionTypes.Default, "По умолчанию", "Default", "обычный", "обычная", "стандартный", "normal", "standard")
        .Add(SIPackages.Core.QuestionTypes.Simple, ViewModel.Properties.Resources.ResourceManager, "SimpleQuestion", "кнопка", "простой", "button")
        .Add(SIPackages.Core.QuestionTypes.Stake, ViewModel.Properties.Resources.ResourceManager, "StakeQuestion", "ставка", "аукцион", "вопрос аукцион", "auction")
        .Add(SIPackages.Core.QuestionTypes.Secret, ViewModel.Properties.Resources.ResourceManager, "SecretQuestion", "секрет", "кот", "кот в мешке", "cat")
        .Add(SIPackages.Core.QuestionTypes.SecretPublicPrice, ViewModel.Properties.Resources.ResourceManager, "SecretPublicPrice", "секрет с известной стоимостью")
        .Add(SIPackages.Core.QuestionTypes.SecretNoQuestion, ViewModel.Properties.Resources.ResourceManager, "SecretNoQuestion", "секрет без вопроса")
        .Add(SIPackages.Core.QuestionTypes.NoRisk, ViewModel.Properties.Resources.ResourceManager, "NoRiskQuestion", "без риска", "спонсорский", "sponsored", "no risk")
        .Add(SIPackages.Core.QuestionTypes.ForAll, ViewModel.Properties.Resources.ResourceManager, "QuestionForAll", "всем", "all")
        .Add(SIPackages.Core.QuestionTypes.StakeAll, ViewModel.Properties.Resources.ResourceManager, "StakeAllQuestion", "для всех ставка", "stake for all");

    /// <summary>
    /// Round types.
    /// </summary>
    public static NamedValues RoundTypes { get; } = new NamedValues()
        .Add(SIPackages.Core.RoundTypes.Standart, Resources.ResourceManager, "Table", "обычный", "стандартный", "standard", "normal")
        .Add(SIPackages.Core.RoundTypes.Final, Resources.ResourceManager, "ThemeList", "финал", "финальный", "final");

    /// <summary>
    /// Answer types.
    /// </summary>
    public static NamedValues AnswerTypes { get; } = new NamedValues()
        .Add(StepParameterValues.SetAnswerTypeType_Text, Resources.ResourceManager, "SetAnswerTypeType_Text")
        .Add(StepParameterValues.SetAnswerTypeType_Select, Resources.ResourceManager, "SetAnswerTypeType_Select", "выбор", "варианты", "тест", "options", "choice")
        .Add(StepParameterValues.SetAnswerTypeType_Number, Resources.ResourceManager, "SetAnswerTypeType_Number", "числовой")
        .Add(StepParameterValues.SetAnswerTypeType_Point, Resources.ResourceManager, "SetAnswerTypeType_Point", "точка", "point")
        .Add(StepParameterValues.SetAnswerTypeType_ManagedByClient, Resources.ResourceManager, "SetAnswerTypeType_ManagedByClient", "мини игра", "html", "minigame");

    /// <summary>
    /// Modes of giving away a secret question.
    /// </summary>
    public static NamedValues SelectionModes { get; } = new NamedValues()
        .Add(StepParameterValues.SetAnswererSelect_Any, Resources.ResourceManager, "SetAnswererSelect_Any", "любому", "всем", "anyone")
        .Add(StepParameterValues.SetAnswererSelect_ExceptCurrent, Resources.ResourceManager, "SetAnswererSelect_ExceptCurrent", "другому", "не себе", "other");

    /// <summary>
    /// Types of content items. Texts have no name: they are written as is.
    /// </summary>
    public static NamedValues ContentTypes { get; } = new NamedValues()
        .Add(SIPackages.Core.ContentTypes.Image, "картинка", "image", "изображение", "фото", "picture")
        .Add(SIPackages.Core.ContentTypes.Audio, "аудио", "audio", "звук", "музыка", "sound")
        .Add(SIPackages.Core.ContentTypes.Video, "видео", "video")
        .Add(SIPackages.Core.ContentTypes.Html, "HTML", "HTML");

    /// <summary>
    /// Placements of content items.
    /// </summary>
    public static NamedValues Placements { get; } = new NamedValues()
        .Add(ContentPlacements.Screen, "на экране", "on screen", "экран")
        .Add(ContentPlacements.Replic, "устно", "spoken", "ведущий", "speech", "showman")
        .Add(ContentPlacements.Background, "фоном", "in background", "фон");

    /// <summary>
    /// Properties of the package itself. Keys are names of <see cref="SIPackages.Package" /> members.
    /// </summary>
    public static NamedValues PackageProperties { get; } = new NamedValues()
        .Add(nameof(SIPackages.Package.Name), Resources.ResourceManager, nameof(Resources.PackageName), "название пакета")
        .Add(nameof(SIPackages.Package.Tags), Resources.ResourceManager, nameof(Resources.Tags))
        .Add(nameof(SIPackages.Package.Date), Resources.ResourceManager, nameof(Resources.CreationDate), "дата")
        .Add(nameof(SIPackages.Package.Publisher), Resources.ResourceManager, nameof(Resources.Publisher))
        .Add(nameof(SIPackages.Package.Restriction), Resources.ResourceManager, nameof(Resources.Restriction))
        .Add(nameof(SIPackages.Package.Difficulty), Resources.ResourceManager, nameof(Resources.Difficulty))
        .Add(nameof(SIPackages.Package.ContactUri), Resources.ResourceManager, nameof(Resources.ContactUri))
        .Add(nameof(SIPackages.Package.Language), Resources.ResourceManager, nameof(Resources.Language))
        .Add(nameof(SIPackages.Package.HasQualityControl), Resources.ResourceManager, nameof(Resources.QualityControl))
        .Add(nameof(SIPackages.Package.Logo), Resources.ResourceManager, nameof(Resources.PackageLogo), "логотип", "logo");

    private NamedValues Add(string key, ResourceManager resources, string resourceName, params string[] synonyms) =>
        Add(key, resources.GetString(resourceName, RussianCulture) ?? key, resources.GetString(resourceName, CultureInfo.InvariantCulture) ?? key, synonyms);

    private NamedValues Add(string key, string ru, string en, params string[] synonyms)
    {
        _values.Add((key, ru, en));

        foreach (var name in synonyms.Prepend(en).Prepend(ru).Prepend(key).Select(Normalize).Where(name => name.Length > 0))
        {
            _keys.TryAdd(name, key);
        }

        return this;
    }

    private static string Normalize(string name) => Punctuation.Replace(name.ToLowerInvariant().Replace('ё', 'е'), " ").Trim();

    /// <summary>
    /// Finds a key by a name.
    /// </summary>
    public string? TryGetKey(string name) => _keys.GetValueOrDefault(Normalize(name));

    /// <summary>
    /// Gets a name in the interface language. Unknown keys are returned as is.
    /// </summary>
    public string GetName(string key)
    {
        foreach (var value in _values)
        {
            if (value.Key == key)
            {
                return Loc.T(value.Ru, value.En);
            }
        }

        return key;
    }
}
