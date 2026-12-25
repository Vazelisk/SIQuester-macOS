using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel.Model;

namespace SIQuester.Mac.Views.Workspaces.NewPackage;

/// <summary>
/// Creates the list of ways to start a package.
/// </summary>
internal static class PackageStarts
{
    /// <summary>
    /// Turns templates of the wizard into list items: ready sets of parameters, other standard templates, templates of the user.
    /// </summary>
    public static IReadOnlyList<PackageStart> Create(IReadOnlyCollection<PackageTemplate> templates)
    {
        var standard = templates.Where(template => template.FileName == null).ToDictionary(template => template.Type);

        return
        [
            .. CreateLayouts(standard[PackageType.Classic], standard[PackageType.Custom]),
            .. WithGroup(
                Loc.T("Другие шаблоны", "Other templates"),
                standard.Values
                    .Where(template => template.Type is not (PackageType.Classic or PackageType.Custom))
                    .Select(template => new PackageStart { Title = template.Name, Description = template.Description, Template = template })),
            .. WithGroup(Loc.T("Мои шаблоны", "My templates"), templates.Where(template => template.FileName != null).Select(CreateOwn))
        ];
    }

    private static IEnumerable<PackageStart> WithGroup(string group, IEnumerable<PackageStart> starts) =>
        starts.Select((start, index) => index == 0 ? start with { Group = group } : start);

    private static IEnumerable<PackageStart> CreateLayouts(PackageTemplate classic, PackageTemplate custom) =>
    [
        new PackageStart
        {
            Group = Loc.T("Готовые варианты", "Ready variants"),
            Title = Loc.T("Классическая игра (3 раунда + финал)", "Classic game (3 rounds + final)"),
            Description = $"{classic.Name}. {classic.Description}",
            Template = classic,
            Layout = PackageLayout.Classic,
        },
        new PackageStart
        {
            Title = Loc.T("Угадай по кадрам: 4 раунда", "Guess by frames: 4 rounds"),
            Description = Loc.T(
                "Раунды из 6, 6, 5 и 5 тем по 4 вопроса, без финала. Если кадры уже лежат в папке, пакет с картинками и ответами быстрее собрать мастером",
                "Rounds of 6, 6, 5 and 5 themes with 4 questions, without a final. If you already have a folder with frames, the wizard adds pictures and answers faster"),
            Template = custom,
            Layout = PackageLayout.Frames,
            HasWizard = true,
        },
        new PackageStart
        {
            Title = Loc.T("Один раунд", "Single round"),
            Description = Loc.T("Короткая игра: 6 тем по 5 вопросов, без финала", "A short game: 6 themes with 5 questions, without a final"),
            Template = custom,
            Layout = PackageLayout.SingleRound,
        },
        new PackageStart
        {
            Title = custom.Name,
            Description = $"{custom.Description}. {Loc.T("За основу берутся числа варианта, выбранного до этого", "Numbers of the previously selected variant are used as a basis")}",
            Template = custom,
            Layout = PackageLayout.Classic,
            IsCustom = true,
        },
    ];

    private static PackageStart CreateOwn(PackageTemplate template) => new()
    {
        Title = template.Name,
        Description = string.IsNullOrEmpty(template.Description)
            ? Loc.T(
                "Копия сохранённого вами пакета со всеми вопросами и файлами. Имя и автор будут заменены",
                "A copy of the package saved by you with all questions and files. Its name and author will be replaced")
            : template.Description,
        Template = template,
    };
}
