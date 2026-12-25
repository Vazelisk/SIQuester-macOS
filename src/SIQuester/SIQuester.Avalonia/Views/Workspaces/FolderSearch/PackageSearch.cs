using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces.FolderSearch;

/// <summary>
/// Searches for a text in package files.
/// </summary>
/// <remarks>
/// Searches in the same places as the original editor: names, authors, sources, comments, texts and answers.
/// Unlike the original, a folder without access does not stop the search: it is a usual case for the home folder on a Mac.
/// </remarks>
internal static class PackageSearch
{
    /// <summary>
    /// Number of characters shown before and after the match.
    /// </summary>
    private const int ContextLength = 120;

    /// <summary>
    /// Finds packages in the folder.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">There is no access to the folder itself. Subfolders without access are skipped.</exception>
    public static IReadOnlyList<string> FindPackages(string folder, bool searchSubfolders, CancellationToken cancellationToken)
    {
        var result = new List<string>();
        var folders = new Stack<string>([folder]);

        while (folders.TryPop(out var current))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                result.AddRange(EnumerateFiles(current).Order(StringComparer.CurrentCultureIgnoreCase));

                if (searchSubfolders)
                {
                    foreach (var subfolder in EnumerateFolders(current).OrderDescending(StringComparer.CurrentCultureIgnoreCase))
                    {
                        folders.Push(subfolder);
                    }
                }
            }
            catch (Exception exc) when (current != folder && exc is (IOException or UnauthorizedAccessException))
            {
                // System folders of the user are protected, and a folder can be removed during the search
            }
        }

        return result;
    }

    private static IEnumerable<string> EnumerateFiles(string folder) => Directory.EnumerateFiles(
        folder,
        "*." + AppSettings.SiqExtension,
        new EnumerationOptions { IgnoreInaccessible = false, MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = FileAttributes.System });

    // Symbolic links are skipped: they can point to a parent folder
    private static IEnumerable<string> EnumerateFolders(string folder) => Directory.EnumerateDirectories(
        folder,
        "*",
        new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReparsePoint });

    /// <summary>
    /// Finds the text in the package file.
    /// </summary>
    public static IReadOnlyList<FoundText> Search(string path, string text, CancellationToken cancellationToken)
    {
        using var stream = File.OpenRead(path);
        using var document = SIDocument.Load(stream);

        return [.. Search(document.Package, path, text, cancellationToken)];
    }

    private static IEnumerable<FoundText> Search(Package package, string path, string text, CancellationToken cancellationToken)
    {
        foreach (var match in package.SearchInfoOwner(text))
        {
            yield return Create(match, path, text, Loc.T("Пакет", "Package"));
        }

        for (var i = 0; i < package.Rounds.Count; i++)
        {
            var round = package.Rounds[i];

            foreach (var match in round.SearchInfoOwner(text))
            {
                yield return Create(match, path, text, FormatRound(round)) with { Round = i };
            }

            for (var j = 0; j < round.Themes.Count; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var theme = round.Themes[j];

                foreach (var match in theme.SearchInfoOwner(text))
                {
                    yield return Create(match, path, text, FormatRound(round), theme.Name) with { Round = i, Theme = j };
                }

                for (var k = 0; k < theme.Questions.Count; k++)
                {
                    foreach (var match in theme.Questions[k].SearchQuestion(text))
                    {
                        yield return Create(match, path, text, FormatRound(round), theme.Name, FormatPrice(theme.Questions[k])) with
                        {
                            Round = i,
                            Theme = j,
                            Question = k
                        };
                    }
                }
            }
        }
    }

    /// <summary>
    /// Rounds are often named by numbers only.
    /// </summary>
    private static string FormatRound(Round round) =>
        round.Name.Length > 0 && round.Name.All(char.IsDigit) ? $"{Loc.T("Раунд", "Round")} {round.Name}" : round.Name;

    private static string FormatPrice(Question question) => question.Price == Question.InvalidPrice
        ? Loc.T("пустой вопрос", "empty question")
        : question.Price.ToString(CultureInfo.InvariantCulture);

    private static FoundText Create(SearchData data, string path, string text, params string[] location)
    {
        var item = data.Item;

        // Different characters can be equal in the current culture, so the match can be longer or shorter than the text
        var start = CultureInfo.CurrentCulture.CompareInfo.IndexOf(item, text, CompareOptions.IgnoreCase, out var length);
        start = Math.Max(0, start);

        var begin = item[..start];
        var end = item[(start + length)..];

        return new FoundText
        {
            Path = path,
            Location = $"{string.Join(" › ", location.Where(name => !string.IsNullOrWhiteSpace(name)))} · {GetKindName(data.Kind)}",
            Begin = begin.Length > ContextLength ? string.Concat("…", begin.AsSpan(begin.Length - ContextLength)) : begin,
            Match = item.Substring(start, length),
            End = end.Length > ContextLength ? string.Concat(end.AsSpan(0, ContextLength), "…") : end,
        };
    }

    private static string GetKindName(ResultKind kind) => kind switch
    {
        ResultKind.Name => Loc.T("название", "name"),
        ResultKind.Author => Loc.T("автор", "author"),
        ResultKind.Source => Loc.T("источник", "source"),
        ResultKind.Comment => Loc.T("комментарий", "comment"),
        ResultKind.Right => Loc.T("правильный ответ", "right answer"),
        ResultKind.Wrong => Loc.T("неправильный ответ", "wrong answer"),
        _ => Loc.T("текст", "text"),
    };
}
