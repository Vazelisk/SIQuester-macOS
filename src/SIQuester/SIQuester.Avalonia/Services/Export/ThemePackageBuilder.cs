using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Creates a new package from selected themes.
/// </summary>
/// <remarks>
/// Items are imported in the same way as between two packages. Unlike the command of the shared view model, files are unpacked in background
/// (a package can contain hundreds of photos), rounds can be kept, and properties of the package are copied.
/// </remarks>
internal static class ThemePackageBuilder
{
    /// <summary>
    /// Creates a document with copies of themes and everything they refer to: media, authors and sources.
    /// </summary>
    /// <param name="source">Source document.</param>
    /// <param name="themes">Themes to copy.</param>
    /// <param name="keepRounds">Copy rounds of themes. Otherwise all themes are placed into one round.</param>
    /// <param name="factory">Creates the document.</param>
    /// <param name="onProgress">Called after every theme with the number of copied themes.</param>
    /// <param name="cancellationToken">Stops the copying.</param>
    public static async Task<QDocument> CreateAsync(
        QDocument source,
        IReadOnlyList<ThemeViewModel> themes,
        bool keepRounds,
        IDocumentViewModelFactory factory,
        Action<int>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var rounds = themes.Select(theme => keepRounds ? theme.OwnerRound : null).Distinct().ToList();
        var document = factory.CreateViewModelFor(CreatePackage(source.Document, rounds));

        try
        {
            for (var i = 0; i < themes.Count; i++)
            {
                var theme = themes[i];

                // Media files are unpacked in background
                var data = await Task.Run(() => new InfoOwnerData(source, theme), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                AddTheme(document, document.Package.Rounds[rounds.IndexOf(keepRounds ? theme.OwnerRound : null)], data);
                onProgress?.Invoke(i + 1);
            }
        }
        catch
        {
            document.Dispose();
            throw;
        }

        document.Changed = true;
        return document;
    }

    private static void AddTheme(QDocument document, RoundViewModel round, InfoOwnerData data)
    {
        using var change = document.OperationsManager.BeginComplexChange();
        round.Themes.Add(new ThemeViewModel((Theme)document.ImportItem(data)));
        change.Commit();
    }

    private static SIDocument CreatePackage(SIDocument source, IEnumerable<RoundViewModel?> rounds)
    {
        var sourcePackage = source.Package;
        var authors = sourcePackage.Info.Authors;

        var document = SIDocument.Create(sourcePackage.Name, "");
        var package = document.Package;

        // The library always adds an author. Players would see an invented name
        package.Info.Authors.Clear();
        package.Info.Authors.AddRange(authors);
        package.Info.Sources.AddRange(sourcePackage.Info.Sources);
        source.CopyAuthorsAndSources(document, sourcePackage);

        package.Language = sourcePackage.Language;
        package.Restriction = sourcePackage.Restriction;
        package.Difficulty = sourcePackage.Difficulty;
        package.Publisher = sourcePackage.Publisher;
        package.ContactUri = sourcePackage.ContactUri;
        package.Tags.AddRange(sourcePackage.Tags);

        foreach (var round in rounds)
        {
            if (round == null)
            {
                package.CreateRound(RoundTypes.Standart, Resources.ThemesCollection);
                continue;
            }

            var copy = package.CreateRound(round.Model.Type, round.Model.Name);
            copy.Info.Authors.AddRange(round.Model.Info.Authors);
            copy.Info.Sources.AddRange(round.Model.Info.Sources);
            copy.Info.Comments.Text = round.Model.Info.Comments.Text;

            if (round.Model.Info.ShowmanComments is { } showmanComments)
            {
                (copy.Info.ShowmanComments ??= new Comments()).Text = showmanComments.Text;
            }

            source.CopyAuthorsAndSources(document, round.Model);
        }

        return document;
    }
}
