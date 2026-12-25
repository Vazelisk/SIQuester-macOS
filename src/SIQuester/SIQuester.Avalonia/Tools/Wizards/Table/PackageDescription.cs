using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Returns the description of the package edited in a table to the opened package: name, authors, tags and so on.
/// </summary>
/// <remarks>
/// A table saved by the application contains the name and all other properties of the package, so an empty value means that it has been removed.
/// A table without the name has been written by hand: only filled values are taken from it.
/// </remarks>
internal static class PackageDescription
{
    /// <summary>
    /// Lists parts of the description which differ from the table.
    /// </summary>
    public static IReadOnlyList<string> GetChanges(SIDocument document, Package source) => [.. FindChanges(document, source).Select(GetTitle)];

    private static string GetTitle(string key) => key switch
    {
        nameof(Info.Authors) => Properties.Resources.Authors,
        nameof(Info.Sources) => Properties.Resources.Sources,
        nameof(Info.Comments) => Loc.T("Комментарий", "Comment"),
        nameof(Info.ShowmanComments) => Loc.T("Комментарий ведущему", "Showman comment"),
        _ => NamedValues.PackageProperties.GetName(key)
    };

    private static List<string> FindChanges(SIDocument document, Package source)
    {
        var isComplete = source.Name.Length > 0;
        var current = Describe(document, document.Package);

        return
        [
            .. Describe(document, source)
                .Where(property => property.Value != current[property.Key] && (isComplete || property.Value.Length > 0 && property.Key != nameof(Package.HasQualityControl)))
                .Select(property => property.Key)
        ];
    }

    private static Dictionary<string, string> Describe(SIDocument document, Package package) => new(PackageProperties.GetValues(package))
    {
        [nameof(Info.Authors)] = Join(document.ResolveAuthors(package.Info.Authors)),
        [nameof(Info.Sources)] = Join(document.ResolveSources(package.Info.Sources)),
        [nameof(Info.Comments)] = CellFormats.NormalizeText(package.Info.Comments.Text),
        [nameof(Info.ShowmanComments)] = CellFormats.NormalizeText(package.Info.ShowmanComments?.Text ?? ""),
    };

    private static string Join(IEnumerable<string> items) => string.Join('\n', CellFormats.NormalizeList(items));

    /// <summary>
    /// Changes the opened package. Changes can be undone, except quality control: it is not a part of the history in the editor too.
    /// </summary>
    public static void Update(QDocument document, Package source)
    {
        var package = document.Package;
        var values = PackageProperties.GetValues(source);

        foreach (var key in FindChanges(document.Document, source))
        {
            switch (key)
            {
                case nameof(Info.Authors):
                    Replace(package.Info.Authors, source.Info.Authors);
                    break;

                case nameof(Info.Sources):
                    Replace(package.Info.Sources, source.Info.Sources);
                    break;

                case nameof(Info.Comments):
                    package.Info.Comments.Text = source.Info.Comments.Text;
                    break;

                case nameof(Info.ShowmanComments):
                    package.Info.ShowmanComments.Text = source.Info.ShowmanComments?.Text ?? "";
                    break;

                case nameof(Package.Tags):
                    Replace(package.Tags, source.Tags);
                    break;

                case nameof(Package.HasQualityControl):
                    package.HasQualityControl = source.HasQualityControl; // Checks the package and tells the user if there are problems
                    break;

                case nameof(Package.Logo):
                    package.Model.Logo = source.Logo;
                    break;

                default:
                    PackageProperties.TryRead(package.Model, key, values[key]);
                    break;
            }
        }

        static void Replace(IList<string> target, IEnumerable<string> values)
        {
            target.ClearOneByOne();

            foreach (var value in values)
            {
                target.Add(value);
            }
        }
    }
}
