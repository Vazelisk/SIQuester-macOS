using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Information about a new package.
/// </summary>
internal sealed record PackageInfo
{
    public string Name { get; init; } = "";

    public IReadOnlyList<string> Authors { get; init; } = [];

    public IReadOnlyList<string> Sources { get; init; } = [];

    public string Comment { get; init; } = "";

    public IReadOnlyList<string> Tags { get; init; } = [];

    public string Language { get; init; } = "";

    public bool HasQualityControl { get; init; }

    /// <summary>
    /// Description of the package given by the source. Properties which cannot be edited in the wizard are taken from it.
    /// </summary>
    public Package? Source { get; init; }
}

/// <summary>
/// Defines where questions are placed in an existing document.
/// </summary>
internal enum DraftPlacement
{
    /// <summary>
    /// New rounds are added after existing ones but before the final round.
    /// </summary>
    NewRounds,

    /// <summary>
    /// Themes are added to one of existing rounds.
    /// </summary>
    ExistingRound,

    /// <summary>
    /// New rounds replace all existing ones.
    /// </summary>
    Replace,
}

/// <summary>
/// Creates documents from drafts and adds drafts to existing documents.
/// </summary>
internal static class DraftInstaller
{
    /// <summary>
    /// Creates a document which has not been saved yet. Media files are kept as pending changes like in any edited document.
    /// </summary>
    /// <remarks>
    /// The document is not shown yet, so the method can be called from a background thread.
    /// </remarks>
    public static QDocument CreateDocument(PackageDraft draft, PackageInfo info, IReadOnlyList<PreparedFile> files, IDocumentViewModelFactory factory)
    {
        var siDocument = SIDocument.Create(info.Name, "");
        var package = siDocument.Package;

        if (info.Source is { } source)
        {
            package.Publisher = source.Publisher;
            package.Restriction = source.Restriction;
            package.Difficulty = source.Difficulty;
            package.ContactUri = source.ContactUri;
            package.Logo = source.Logo;
            package.Info.ShowmanComments = source.Info.ShowmanComments;
        }

        package.Info.Authors.Clear();
        package.Info.Authors.AddRange(info.Authors);
        package.Info.Sources.AddRange(info.Sources);
        package.Date = info.Source is { Date.Length: > 0 } ? info.Source.Date : DateTime.Now.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        package.Language = info.Language;
        package.HasQualityControl = info.HasQualityControl;
        package.Info.Comments.Text = info.Comment;
        package.Tags.AddRange(info.Tags);
        package.Rounds.AddRange(draft.Rounds.Select(round => round.Model));

        var document = factory.CreateViewModelFor(siDocument);

        try
        {
            MediaStorageViewModel[] storages = [document.Images, document.Audio, document.Video, document.Html];

            // A new document has no history: otherwise the first "Undo" would remove files from questions
            foreach (var storage in storages)
            {
                storage.Changed -= document.OperationsManager.AddChange;
            }

            AddFiles(document, draft.Rounds.Select(round => round.Model), files);

            foreach (var storage in storages)
            {
                storage.Changed += document.OperationsManager.AddChange;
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

    /// <summary>
    /// Adds the draft to the document as one undo step.
    /// </summary>
    /// <param name="document">Target document.</param>
    /// <param name="draft">Package draft.</param>
    /// <param name="files">Media files.</param>
    /// <param name="placement">Place of new questions.</param>
    /// <param name="round">Target round for <see cref="DraftPlacement.ExistingRound" />.</param>
    /// <param name="description">New description of the package or null to keep the current one.</param>
    /// <returns>The first added item.</returns>
    public static IItemViewModel AddToDocument(
        QDocument document,
        PackageDraft draft,
        IReadOnlyList<PreparedFile> files,
        DraftPlacement placement,
        RoundViewModel? round = null,
        Package? description = null)
    {
        IItemViewModel? result = null;
        RestoreLinks(document, draft, description);

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            AddFiles(document, draft.Rounds.Select(item => item.Model), files, description);

            if (placement == DraftPlacement.ExistingRound && round != null)
            {
                foreach (var theme in draft.Themes)
                {
                    var themeViewModel = new ThemeViewModel(theme.Model);
                    round.Themes.Add(themeViewModel);
                    result ??= themeViewModel;
                }
            }
            else
            {
                var oldRounds = document.Package.Rounds.ToArray();
                var index = GetNewRoundIndex(document.Package);

                foreach (var item in draft.Rounds)
                {
                    var roundViewModel = new RoundViewModel(item.Model) { IsExpanded = true };
                    document.Package.Rounds.Insert(index++, roundViewModel);
                    result ??= roundViewModel;
                }

                // Old rounds are removed after new ones are added: media files used by both must stay in the package
                if (placement == DraftPlacement.Replace)
                {
                    foreach (var oldRound in oldRounds)
                    {
                        document.Package.Rounds.Remove(oldRound);
                    }
                }
            }

            if (description != null)
            {
                PackageDescription.Update(document, description);
            }

            change.Commit();
        }

        return result ?? document.Package;
    }

    /// <summary>
    /// Replaces names of authors and sources with links to their cards in the package: a table contains names only.
    /// </summary>
    private static void RestoreLinks(QDocument document, PackageDraft draft, Package? description)
    {
        var global = document.Package.Model.Global;
        var authors = global.Authors.ToLookup(author => author.ToString(), author => $"@{author.Id}");
        var sources = global.Sources.ToLookup(source => source.ToString(), source => $"@{source.Id}");

        IEnumerable<InfoOwner> owners = draft.Rounds.Select(round => round.Model);

        foreach (var info in owners
            .Concat(draft.Themes.Select(theme => theme.Model))
            .Concat(draft.Questions.Select(question => question.Model))
            .Concat(description == null ? [] : [description])
            .Select(owner => owner.Info))
        {
            Replace(info.Authors, authors);
            Replace(info.Sources, sources);
        }

        static void Replace(List<string> names, ILookup<string, string> links)
        {
            for (var i = 0; i < names.Count; i++)
            {
                names[i] = links[names[i]].FirstOrDefault(names[i]);
            }
        }
    }

    /// <summary>
    /// Gets a place for new rounds: the final round must stay the last one.
    /// </summary>
    public static int GetNewRoundIndex(PackageViewModel package)
    {
        var index = package.Rounds.Count;

        while (index > 0 && package.Rounds[index - 1].Model.Type == RoundTypes.Final)
        {
            index--;
        }

        return index > 0 ? index : package.Rounds.Count;
    }

    /// <summary>
    /// Adds media files and updates references if files get other names.
    /// </summary>
    private static void AddFiles(QDocument document, IEnumerable<Round> rounds, IReadOnlyList<PreparedFile> files, Package? description = null)
    {
        var newNames = new Dictionary<(string ContentType, string Name), string>();

        foreach (var (file, path) in files)
        {
            var storage = document.GetCollectionByMediaType(file.Source.ContentType);

            if (path == null)
            {
                continue;
            }

            // Names must differ not only by letter case: such packages cannot be unpacked on Windows
            var name = FileHelper.GenerateUniqueFileName(
                file.Name,
                value => storage.Files.Any(item => string.Equals(item.Model.Name, value, StringComparison.OrdinalIgnoreCase)));

            var item = storage.AddFile(path, name);

            if (item.Model.Name != file.Name)
            {
                newNames[(file.Source.ContentType, file.Name)] = item.Model.Name;
            }
        }

        if (newNames.Count == 0)
        {
            return;
        }

        if (description?.LogoItem is { IsRef: true } logo && newNames.TryGetValue((logo.Type, logo.Value), out var logoName))
        {
            description.Logo = $"@{logoName}";
        }

        var questions = rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions);

        foreach (var content in questions.SelectMany(question => question.GetContent().Concat(question.GetScriptContent())))
        {
            if (content.IsRef && newNames.TryGetValue((content.Type, content.Value), out var newName))
            {
                content.Value = newName;
            }
        }
    }
}
