using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Reads and writes question content in one cell.
/// </summary>
/// <remarks>
/// <para>A usual cell contains a text. Any other content is written with tags in double square brackets:</para>
/// <code>
/// Назовите фильм            text on the screen
/// [[film01_1.jpg|5]]        file which is shown for 5 seconds
/// [[music.mp3|вместе]]      file which is played together with the next item
/// [[|устно]] Внимание!      text said by the showman
/// [[]] Ещё один текст       separate text
/// </code>
/// </remarks>
internal static class ContentCell
{
    /// <summary>
    /// Empty text. An empty cell means that there is no content at all.
    /// </summary>
    public const string EmptyText = "[[]]";

    private static readonly string[] TogetherNames = ["вместе", "together"];
    private static readonly string[] LinkNames = ["ссылка", "link"];

    /// <summary>
    /// Is the address external.
    /// </summary>
    public static bool IsLink(string value) =>
        value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    #region Reading

    /// <summary>
    /// Reads content items. Names of files are returned as they are written in the cell.
    /// </summary>
    /// <param name="text">Cell text.</param>
    /// <param name="detectFiles">Consider a cell with file names only as files, not as a text.</param>
    /// <param name="unknownOptions">Receives options that have not been recognized.</param>
    public static List<ContentItem> Parse(string text, bool detectFiles = false, ICollection<string>? unknownOptions = null)
    {
        var segments = CellMarkup.Split(text);

        if (segments.Count == 1)
        {
            var value = CellFormats.NormalizeText(segments[0].Text);
            return value.Length == 0 ? [] : detectFiles && TryParseFiles(value) is { } files ? files : [CreateText(value)];
        }

        var result = new List<ContentItem>();

        foreach (var (tag, segmentText) in segments)
        {
            var value = CellFormats.NormalizeText(segmentText);

            if (tag != null)
            {
                var item = ParseTag(tag, unknownOptions);
                result.Add(item);

                if (item.Type == ContentTypes.Text)
                {
                    item.Value = value; // The tag describes the text after it
                    continue;
                }
            }

            if (value.Length > 0)
            {
                result.Add(CreateText(value));
            }
        }

        return result;
    }

    private static ContentItem CreateText(string value) => new() { Type = ContentTypes.Text, Value = value };

    /// <summary>
    /// Creates an item described by the tag. A tag without a file name describes a text.
    /// </summary>
    private static ContentItem ParseTag(IReadOnlyList<string> tag, ICollection<string>? unknownOptions)
    {
        var name = tag[0].Trim();
        var item = name.Length == 0 ? CreateText("") : CreateFile(name);

        foreach (var option in tag.Skip(1).Select(option => option.Trim()).Where(option => option.Length > 0))
        {
            if (TogetherNames.Contains(option, StringComparer.OrdinalIgnoreCase))
            {
                item.WaitForFinish = false;
            }
            else if (LinkNames.Contains(option, StringComparer.OrdinalIgnoreCase))
            {
                item.IsRef = false;
            }
            else if (CellFormats.TryParseDuration(option, out var duration))
            {
                item.Duration = duration;
            }
            else if (NamedValues.Placements.TryGetKey(option) is { } placement)
            {
                item.Placement = placement;
            }
            else if (name.Length > 0 && NamedValues.ContentTypes.TryGetKey(option) is { } type)
            {
                item.Type = type;
            }
            else
            {
                unknownOptions?.Add(option);
            }
        }

        return item;
    }

    /// <summary>
    /// Reads a list of files. Returns null if the text is not a list of files.
    /// </summary>
    private static List<ContentItem>? TryParseFiles(string text)
    {
        var names = SplitFiles(text);
        return names.Count > 0 && names.All(name => GetTypeByName(name) != null) ? [.. names.Select(CreateFile)] : null;
    }

    /// <summary>
    /// Divides a list of file names.
    /// </summary>
    public static List<string> SplitFiles(string text) =>
        [.. text.Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>
    /// Creates an item for a file or a link.
    /// </summary>
    public static ContentItem CreateFile(string name) => new()
    {
        Type = GetTypeByName(name) ?? ContentTypes.Image,
        Value = name,
        IsRef = !IsLink(name),
    };

    private static string? GetTypeByName(string name)
    {
        if (!IsLink(name))
        {
            return MediaFormats.TryGetContentType(name) ?? (MediaFormats.IsMediaName(name) ? ContentTypes.Image : null);
        }

        return Uri.TryCreate(name, UriKind.Absolute, out var uri) ? MediaFormats.TryGetContentType(uri.AbsolutePath) : null;
    }

    #endregion

    #region Writing

    /// <summary>
    /// Can the item be written as a file name without a tag.
    /// </summary>
    public static bool IsPlainFile(ContentItem item) =>
        item.Type != ContentTypes.Text
        && item.WaitForFinish
        && item.Placement == new ContentItem { Type = item.Type }.Placement
        && item.IsRef == !IsLink(item.Value)
        && GetTypeByName(item.Value) == item.Type
        && item.Value == item.Value.Trim()
        && item.Value.IndexOfAny([';', '\n']) < 0
        && !CellMarkup.HasTags(item.Value);

    /// <summary>
    /// Is the item a text which is shown on the screen without any options.
    /// </summary>
    public static bool IsPlainText(ContentItem item) =>
        item is { Type: ContentTypes.Text, Placement: ContentPlacements.Screen, WaitForFinish: true, IsRef: false } && item.Duration == TimeSpan.Zero;

    /// <summary>
    /// Writes content so that <see cref="Parse" /> gives the same items.
    /// </summary>
    /// <param name="items">Content items.</param>
    /// <param name="detectFiles">The same value will be used for reading.</param>
    public static string Format(IReadOnlyList<ContentItem> items, bool detectFiles = false)
    {
        if (items.Count == 1 && IsPlainText(items[0]))
        {
            var value = CellMarkup.EscapeText(CellFormats.NormalizeText(items[0].Value));
            return detectFiles && TryParseFiles(value) != null ? EmptyText + value : value;
        }

        if (detectFiles && items.Count > 0 && items.All(item => IsPlainFile(item) && item.Duration == TimeSpan.Zero))
        {
            return string.Join("; ", items.Select(item => item.Value));
        }

        var result = new StringBuilder();
        var isTextBefore = false;

        foreach (var item in items)
        {
            if (result.Length > 0)
            {
                result.Append('\n');
            }

            var isText = item.Type == ContentTypes.Text && !item.IsRef;

            // An empty text needs a tag too, otherwise it would be lost
            if (!isText || isTextBefore || !IsPlainText(item) || string.IsNullOrWhiteSpace(item.Value))
            {
                result.Append(CreateTag(item, isText));
            }

            if (isText)
            {
                result.Append(CellMarkup.EscapeText(CellFormats.NormalizeText(item.Value)));
            }

            isTextBefore = isText;
        }

        return result.ToString();
    }

    private static string CreateTag(ContentItem item, bool isText)
    {
        var parts = new List<string> { isText ? "" : item.Value };

        if (!isText)
        {
            if (GetTypeByName(item.Value) != item.Type)
            {
                parts.Add(NamedValues.ContentTypes.GetName(item.Type));
            }

            if (!item.IsRef && !IsLink(item.Value))
            {
                parts.Add(Loc.T(LinkNames[0], LinkNames[1]));
            }
        }

        if (item.Placement != new ContentItem { Type = item.Type }.Placement)
        {
            parts.Add(NamedValues.Placements.GetName(item.Placement));
        }

        if (item.Duration != TimeSpan.Zero)
        {
            parts.Add(CellFormats.FormatDuration(item.Duration));
        }

        if (!item.WaitForFinish)
        {
            parts.Add(Loc.T(TogetherNames[0], TogetherNames[1]));
        }

        return CellMarkup.CreateTag(parts) + (isText ? " " : "");
    }

    #endregion
}
