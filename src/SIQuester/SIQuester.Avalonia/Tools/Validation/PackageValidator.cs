using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.Helpers;
using System.Xml;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Result of the package check.
/// </summary>
/// <param name="PackageName">Name of the package.</param>
/// <param name="Totals">General numbers or null if the package cannot be loaded.</param>
/// <param name="Findings">Found problems in the order of the package.</param>
internal sealed record ValidationReport(string PackageName, PackageTotals? Totals, IReadOnlyList<Finding> Findings)
{
    /// <summary>
    /// Texts for the spelling check: it is performed separately because dictionaries do not work in background.
    /// </summary>
    public IReadOnlyList<SpellingText> Texts { get; init; } = [];
}

/// <summary>
/// Checks packages for errors. Works with a copy of the package and can be executed in background.
/// </summary>
internal static class PackageValidator
{
    /// <summary>
    /// Number of external links checked at the same time.
    /// </summary>
    private const int MaxLinkRequests = 8;

    /// <summary>
    /// Checks the package and its saved file.
    /// </summary>
    public static ValidationReport Check(PackageSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        var findings = new List<Finding>();
        var savedFiles = new HashSet<SnapshotFile>(ReferenceEqualityComparer.Instance);

        if (snapshot.Path != null)
        {
            findings.AddRange(ArchiveRules.Check(snapshot.Path, snapshot, savedFiles));
        }

        if (snapshot.IsChanged)
        {
            findings.AddRange(ArchiveRules.CheckFileSize(snapshot.Files.Sum(file => Math.Max(0, file.Length)), snapshot));
        }

        var media = new MediaRules(snapshot);
        var elements = ElementContext.Enumerate(snapshot).ToArray();

        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            findings.AddRange(PackageRules.Check(element));

            if (element is QuestionContext question)
            {
                findings.AddRange(QuestionRules.Check(question));
                findings.AddRange(media.CheckContent(question));
            }
        }

        var questions = elements.OfType<QuestionContext>().ToArray();
        findings.AddRange(QuestionRules.CheckRepeated(questions));
        findings.AddRange(QuestionRules.CheckStubs(questions));
        findings.AddRange(media.CheckFiles(cancellationToken));
        findings.AddRange(media.CheckNewFiles(savedFiles));

        if (findings.Any(IsLoss))
        {
            KeepUnusedFiles(findings);
        }

        return new ValidationReport(snapshot.Package.Name, PackageTotals.Create(snapshot, media), Sort(findings)) { Texts = [.. PackageSpelling.GetTexts(elements)] };
    }

    /// <summary>
    /// Is something missing in the package: a file, content of a question or a part of the markup.
    /// </summary>
    private static bool IsLoss(Finding finding) => finding is { RuleId: "Q01" or "I01" or "P05" or "X00" or "X02" or "X08" } or { RuleId: "I03", Fix: null };

    /// <summary>
    /// When something is missing, an unused file can be exactly what is missing: for example, the author has added pictures and has not filled questions yet.
    /// So it is not safe to remove it automatically.
    /// </summary>
    private static void KeepUnusedFiles(List<Finding> findings)
    {
        for (var i = 0; i < findings.Count; i++)
        {
            if (findings[i].Fix?.Kind == FixKind.RemoveFile)
            {
                findings[i] = findings[i] with
                {
                    Fix = null,
                    Details = Loc.T(
                        "Но в пакете есть незаполненные вопросы или не хватает файлов. Возможно, нужен именно этот",
                        "But there are empty questions or missing files in the package. Maybe this file is required")
                };
            }
        }
    }

    /// <summary>
    /// Checks a file without opening it in the editor. Even a completely damaged file can be checked.
    /// </summary>
    public static ValidationReport CheckFile(string path, CancellationToken cancellationToken = default)
    {
        PackageSnapshot snapshot;

        try
        {
            snapshot = PackageSnapshot.Load(path);
        }
        catch (Exception exc)
        {
            var findings = ArchiveRules.Check(path, null);

            if (findings.All(finding => finding.Severity != Severity.Error))
            {
                // The rules have not explained why the package cannot be loaded
                var error = exc is XmlException xmlError
                    ? ArchiveRules.FindMarkupError(xmlError)
                    : new Finding("C01", Severity.Error, Loc.T("Пакет не открывается", "The package cannot be opened")) { Area = FindingArea.File, Details = exc.GetDescription() };

                findings = [error, .. findings];
            }

            return new ValidationReport(Path.GetFileNameWithoutExtension(path), null, findings);
        }

        using (snapshot)
        {
            return Check(snapshot, cancellationToken);
        }
    }

    /// <summary>
    /// Checks that external links are available. Requires the internet.
    /// </summary>
    /// <param name="snapshot">Package.</param>
    /// <param name="checkLink">Returns an error text or null if the link is available.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task<IReadOnlyList<Finding>> CheckLinksAsync(
        PackageSnapshot snapshot,
        Func<Uri, CancellationToken, Task<string?>> checkLink,
        CancellationToken cancellationToken = default)
    {
        var links = ElementContext.Enumerate(snapshot)
            .OfType<QuestionContext>()
            .Where(context => !context.IsEmpty)
            .SelectMany(context => context.Content.Select(item => (Context: context, Item: item)))
            .Where(link => link.Item.Type != ContentTypes.Text && !link.Item.IsRef)
            .Select(link => (link.Context, link.Item, Uri: Uri.TryCreate(link.Item.Value, UriKind.Absolute, out var uri) ? uri : null))
            .Where(link => link.Uri is { } uri && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .ToArray();

        var errors = new Dictionary<Uri, string?>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxLinkRequests, CancellationToken = cancellationToken };

        await Parallel.ForEachAsync(links.Select(link => link.Uri!).Distinct(), options, async (uri, token) =>
        {
            var error = await checkLink(uri, token);

            lock (errors)
            {
                errors[uri] = error;
            }
        });

        return
        [
            .. links
                .Where(link => errors[link.Uri!] != null)
                .Select(link => link.Context.Find(
                    link.Item,
                    "I02",
                    Severity.Warning,
                    Loc.T($"Ссылка недоступна: {link.Item.Value}", $"The link is not available: {link.Item.Value}"),
                    errors[link.Uri!]))
        ];
    }

    /// <summary>
    /// Sorts findings by their places: the file, the package, rounds, media files.
    /// </summary>
    public static IReadOnlyList<Finding> Sort(IEnumerable<Finding> findings) =>
    [
        .. findings
            .OrderBy(finding => finding.Area)
            .ThenBy(finding => finding.Path?.Round ?? -1)
            .ThenBy(finding => finding.Path?.Theme ?? -1)
            .ThenBy(finding => finding.Path?.Question ?? -1)
            .ThenBy(finding => finding.Severity)
            .ThenBy(finding => finding.RuleId, StringComparer.Ordinal)
    ];
}
