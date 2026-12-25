using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.ViewModel;
using System.Text;
using System.Xml;

namespace SIQuester.Model;

/// <summary>
/// Contains package object data used in copy-paste and drag-and-drop operations.
/// </summary>
[Serializable]
public sealed class InfoOwnerData
{
    public enum Level { Package, Round, Theme, Question };

    public InfoOwnerData()
    {
    }

    public Level ItemLevel { get; set; }

    public string ItemData { get; set; } = "";

    public AuthorInfo[] Authors { get; set; } = Array.Empty<AuthorInfo>();

    public SourceInfo[] Sources { get; set; } = Array.Empty<SourceInfo>();

    public Dictionary<string, string> Images { get; set; } = new();

    public Dictionary<string, string> Audio { get; set; } = new();

    public Dictionary<string, string> Video { get; set; } = new();

    public Dictionary<string, string> Html { get; set; } = new();

    public InfoOwnerData(QDocument document, IItemViewModel item)
        : this(document.Document, item.GetModel(), contentItem => GetMediaPath(document, contentItem))
    {
    }

    /// <summary>
    /// Creates item data.
    /// </summary>
    /// <param name="document">Document which contains the item.</param>
    /// <param name="model">Item model.</param>
    /// <param name="getMediaPath">Gets path of a file with item media or null if the file does not exist.</param>
    internal InfoOwnerData(SIDocument document, InfoOwner model, Func<ContentItem, string?> getMediaPath)
    {
        var sb = new StringBuilder();

        using (var writer = SafeXmlWriter.Create(sb, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            model.WriteXml(writer);
        }

        ItemData = sb.ToString();

        ItemLevel =
            model is Package ? Level.Package :
            model is Round ? Level.Round :
            model is Theme ? Level.Theme : Level.Question;

        GetLinks(document, model);
        GetMedia(model, getMediaPath);
    }

    public InfoOwner GetItem()
    {
        InfoOwner item = ItemLevel switch
        {
            Level.Package => new Package(),
            Level.Round => new Round(),
            Level.Theme => new Theme(),
            _ => new Question(),
        };

        using (var sr = new StringReader(ItemData))
        {
            using var reader = XmlReader.Create(sr);
            reader.Read();
            item.ReadXml(reader);
        }

        return item;
    }

    /// <summary>
    /// Gets authors and sources the item refers to.
    /// </summary>
    private void GetLinks(SIDocument document, InfoOwner model)
    {
        var authors = new HashSet<AuthorInfo>();
        var sources = new HashSet<SourceInfo>();

        // Nested items can have their own links
        foreach (var owner in GetOwners(model))
        {
            for (var i = 0; i < owner.Info.Authors.Count; i++)
            {
                if (document.GetLink(owner.Info.Authors, i) is AuthorInfo author)
                {
                    authors.Add(author);
                }
            }

            for (var i = 0; i < owner.Info.Sources.Count; i++)
            {
                if (document.GetLink(owner.Info.Sources, i) is SourceInfo source)
                {
                    sources.Add(source);
                }
            }
        }

        Authors = authors.ToArray();
        Sources = sources.ToArray();
    }

    private static IEnumerable<InfoOwner> GetOwners(InfoOwner model)
    {
        IEnumerable<InfoOwner> children = model switch
        {
            Package package => package.Rounds,
            Round round => round.Themes,
            Theme theme => theme.Questions,
            _ => Array.Empty<InfoOwner>()
        };

        return children.SelectMany(GetOwners).Prepend(model);
    }

    private void GetMedia(InfoOwner model, Func<ContentItem, string?> getMediaPath)
    {
        foreach (var contentItem in GetOwners(model).OfType<Question>().SelectMany(question => question.GetContent().Concat(question.GetScriptContent())))
        {
            if (!contentItem.IsRef)
            {
                continue;
            }

            var files = contentItem.Type switch
            {
                ContentTypes.Image => Images,
                ContentTypes.Audio => Audio,
                ContentTypes.Video => Video,
                ContentTypes.Html => Html,
                _ => null,
            };

            if (files != null && !files.ContainsKey(contentItem.Value) && getMediaPath(contentItem) is { } path)
            {
                files.Add(contentItem.Value, path);
            }
        }
    }

    private static string? GetMediaPath(QDocument document, ContentItem contentItem)
    {
        try
        {
            return document.TryGetCollectionByMediaType(contentItem.Type)?.Wrap(contentItem.Value).Uri;
        }
        catch (FileNotFoundException)
        {
            return null; // The reference is already broken. It must not prevent the item from being copied
        }
    }
}
