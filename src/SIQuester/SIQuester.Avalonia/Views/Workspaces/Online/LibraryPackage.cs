using SIQuester.Mac.Helpers;
using SIStorageService.ViewModel;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces.Online;

/// <summary>
/// Describes a package of the online library.
/// </summary>
public sealed class LibraryPackage(PackageViewModel model)
{
    private const double BytesInMegabyte = 1024 * 1024;

    internal PackageViewModel Model { get; } = model;

    public string Name { get; } = string.IsNullOrWhiteSpace(model.Model.Name) ? Loc.T("Без названия", "Without a name") : model.Model.Name;

    public string Authors { get; } = Join(model.Authors);

    public string Tags { get; } = Join(model.Tags);

    public bool HasAuthors => Authors.Length > 0;

    public bool HasTags => Tags.Length > 0;

    /// <summary>
    /// Publisher, number of questions, size and date.
    /// </summary>
    public string Details { get; } = string.Join(" · ", GetDetails(model).Where(text => !string.IsNullOrEmpty(text)));

    private static string Join(IEnumerable<string> values) => string.Join(", ", values.Where(value => !string.IsNullOrWhiteSpace(value)));

    private static IEnumerable<string?> GetDetails(PackageViewModel model)
    {
        var package = model.Model;

        yield return model.Publisher;
        yield return package.QuestionCount > 0 ? CountText.Questions(package.QuestionCount.Value) : null;
        yield return package.Size > 0
            ? $"{(package.Size.Value / BytesInMegabyte).ToString("0.#", CultureInfo.CurrentUICulture)} {Loc.T("МБ", "MB")}"
            : null;
        yield return package.Difficulty > 0 ? $"{Loc.T("сложность", "difficulty")} {package.Difficulty}" : null;
        yield return package.CreateDate?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        yield return Join(model.Restrictions);
    }
}
