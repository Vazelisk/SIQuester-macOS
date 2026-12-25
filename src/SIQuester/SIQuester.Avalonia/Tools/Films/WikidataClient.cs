using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Views.Workspaces.About;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Films;

/// <summary>
/// Finds films in Wikidata, a free directory which needs no registration. Nothing except the title is sent there.
/// </summary>
/// <remarks>
/// A search takes two requests. The first one finds up to 50 films and gets only their titles, the second one gets details of the most suitable films.
/// </remarks>
/// <param name="handler">Sends requests. Replaced in tests.</param>
internal sealed partial class WikidataClient(HttpMessageHandler handler) : IFilmDirectory
{
    private const string ServiceAddress = "https://www.wikidata.org/w/api.php";

    /// <summary>
    /// The service requires the name of the program and an address of its authors. Without the address only 10 requests a minute are allowed instead of 200.
    /// </summary>
    /// <remarks>https://www.mediawiki.org/wiki/Wikimedia_APIs/Rate_limits</remarks>
    private static readonly string UserAgent = $"SIQuester-macOS/{typeof(WikidataClient).Assembly.GetName().Version?.ToString(3)} ({AboutPageModel.AppAddress})";

    /// <summary>
    /// Anything that has an identifier of Kinopoisk or one of these types: film, animated film (feature, anime, short), television film, series, miniseries, animated series.
    /// </summary>
    private const string FilmFilter =
        "haswbstatement:P2603|P31=Q11424|P31=Q202866|P31=Q29168811|P31=Q20650540|P31=Q24862|P31=Q506240|P31=Q5398426|P31=Q1259759|P31=Q581714|P31=Q117467246|P31=Q63952888";

    private const string TitleProperty = "P1476";
    private const string PublicationDateProperty = "P577";
    private const string StartDateProperty = "P580";

    /// <summary>
    /// Titles which do not depend on the language.
    /// </summary>
    private const string CommonLanguage = "mul";

    private const string EnglishLanguage = "en";

    /// <summary>
    /// Maximum number of films in an answer of the service.
    /// </summary>
    private const int MaxFoundCount = 50;

    /// <summary>
    /// Details of one film take tens of kilobytes.
    /// </summary>
    private const int MaxFilmCount = 12;

    /// <summary>
    /// Shorter words are not compared with similar ones: they are similar to everything.
    /// </summary>
    private const int MinFuzzyLength = 4;

    /// <summary>
    /// Longer texts are not titles, and the service refuses them.
    /// </summary>
    private const int MaxTitleLength = 200;

    /// <summary>
    /// Temporary errors of the service: too many people search at the same time.
    /// </summary>
    private static readonly string[] BusyCodes = ["cirrussearch-too-busy-error", "ratelimited", "maxlag", "readonly"];

    /// <summary>
    /// Dates with a lower precision contain only a decade or a century.
    /// </summary>
    private const int YearPrecision = 9;

    private readonly HttpClient _client = new(handler, false) { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>
    /// Pauses before the request is repeated when the service is busy.
    /// </summary>
    internal IReadOnlyList<TimeSpan> RetryDelays { get; init; } = [TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(4)];

    /// <summary>
    /// Client which uses the network.
    /// </summary>
    public static WikidataClient Default { get; } = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All });

    /// <inheritdoc />
    public async Task<IReadOnlyList<Film>> FindAsync(string title, int? year, string language, CancellationToken cancellationToken)
    {
        var text = SpaceRegex().Replace(QuoteRegex().Replace(title, " "), " ").Trim();
        text = text.Length > MaxTitleLength ? text[..MaxTitleLength].TrimEnd() : text;

        if (text.Length == 0)
        {
            return [];
        }

        var key = FilmTitle.GetKey(text);

        // Titles in this language are compared with the text
        var textLanguage = language != EnglishLanguage && FilmTitle.HasCyrillic(text) == FilmTitle.HasCyrillic(GetSample(language)) ? language : EnglishLanguage;
        var candidates = await SearchAsync($"inlabel:\"{text}@{string.Join(',', GetLanguages(language))}\" {FilmFilter}", textLanguage, cancellationToken);

        string[] words =
        [
            .. OperatorRegex().Replace(text, " ").Split(' ')
                .Select(word => word.TrimStart('-', '+'))
                .Select(word => word is "AND" or "OR" or "NOT" ? word.ToLowerInvariant() : word)
                .Where(word => word.Length > 0)
        ];

        if (candidates.Count == 0 && words.Length > 0)
        {
            // Some words are absent or stay in another order
            candidates = await SearchAsync($"{string.Join(' ', words)} {FilmFilter}", textLanguage, cancellationToken);
        }

        if (candidates.Count == 0 && words.Length > 0)
        {
            // There are misprints
            candidates = await SearchAsync($"{string.Join(' ', words.Select(word => word.Length < MinFuzzyLength ? word : word + "~"))} {FilmFilter}", textLanguage, cancellationToken);
        }

        if (candidates.Count == 0)
        {
            return [];
        }

        var ids = candidates.OrderBy(candidate => candidate.GetDistance(key)).Take(MaxFilmCount).Select(candidate => candidate.Id);
        var films = await GetFilmsAsync(ids, language, cancellationToken);

        return
        [
            .. films
                .OrderBy(film => GetPlace(film.AllTitles.Any(item => FilmTitle.GetKey(item) == key), film.Year, year))
                .ThenByDescending(film => film.Popularity)
        ];
    }

    /// <summary>
    /// The less the number, the more suitable the film.
    /// </summary>
    private static int GetPlace(bool hasSameTitle, int? filmYear, int? year) => year == null ? hasSameTitle ? 0 : 1 : Math.Abs((filmYear ?? 0) - year.Value) switch
    {
        0 => hasSameTitle ? 0 : 2,
        1 => hasSameTitle ? 1 : 3, // Festivals show films a year earlier than cinemas
        _ => hasSameTitle ? 4 : 5
    };

    #region Requests

    /// <summary>
    /// Found item without details.
    /// </summary>
    private sealed record Candidate(string Id, IReadOnlyList<string> Labels, IReadOnlyList<string> Aliases)
    {
        /// <summary>
        /// The less the number, the more the title looks like the text.
        /// </summary>
        public int GetDistance(string key) =>
            Labels.Any(label => FilmTitle.GetKey(RemoveNote(label)) == key) ? 0
            : Aliases.Any(alias => FilmTitle.GetKey(RemoveNote(alias)) == key) ? 1
            : Labels.Any(label => FilmTitle.GetKey(label).StartsWith(key, StringComparison.Ordinal)) ? 2
            : 3;
    }

    private async Task<IReadOnlyList<Candidate>> SearchAsync(string query, string language, CancellationToken cancellationToken)
    {
        using var answer = await SendAsync(
            [
                ("action", "query"),
                ("generator", "search"),
                ("gsrsearch", query),
                ("gsrnamespace", "0"),
                ("gsrlimit", MaxFoundCount.ToString(CultureInfo.InvariantCulture)),
                ("prop", "entityterms"),
                ("wbetterms", "label|alias"),
                ("wbetlanguage", language)
            ],
            cancellationToken);

        return
        [
            .. from page in Enumerate(Find(answer.RootElement, "query", "pages"))
               let id = GetText(Find(page, "title"))
               where id != null
               orderby GetNumber(Find(page, "index")) ?? int.MaxValue
               let terms = Find(page, "entityterms")
               select new Candidate(id, GetTexts(Find(terms, "label")), GetTexts(Find(terms, "alias")))
        ];
    }

    private async Task<IReadOnlyList<Film>> GetFilmsAsync(IEnumerable<string> ids, string language, CancellationToken cancellationToken)
    {
        using var answer = await SendAsync(
            [
                ("action", "wbgetentities"),
                ("ids", string.Join('|', ids)),
                ("props", "labels|aliases|descriptions|claims|sitelinks"),
                ("languages", string.Join('|', GetLanguages(language)))
            ],
            cancellationToken);

        var entities = Find(answer.RootElement, "entities");

        return entities.ValueKind == JsonValueKind.Object
            ? [.. entities.EnumerateObject().Select(entity => ReadFilm(entity.Value, language)).Where(film => film.Title.Length > 0)]
            : [];
    }

    /// <summary>
    /// Sends a request and reads the answer. When the service is busy, the request is repeated.
    /// </summary>
    private async Task<JsonDocument> SendAsync(IEnumerable<(string Name, string Value)> parameters, CancellationToken cancellationToken)
    {
        var address = $"{ServiceAddress}?format=json&formatversion=2&{string.Join('&', parameters.Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"))}";

        foreach (var delay in RetryDelays.Prepend(TimeSpan.Zero))
        {
            await Task.Delay(delay, cancellationToken);

            if (await TrySendAsync(address, cancellationToken) is { } answer)
            {
                return answer;
            }
        }

        throw new FilmDirectoryException(Loc.T("Wikidata сейчас перегружена. Повторите поиск через минуту.", "Wikidata is busy now. Repeat the search in a minute."));
    }

    /// <summary>
    /// Sends a request. Every failure gets a text for the user.
    /// </summary>
    /// <returns>Answer or null if the service is busy.</returns>
    private async Task<JsonDocument?> TrySendAsync(string address, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            using var response = await _client.SendAsync(request, cancellationToken);

            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new FilmDirectoryException(GetFailureText($"HTTP {(int)response.StatusCode}"));
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var answer = await JsonDocument.ParseAsync(stream, default, cancellationToken);

            if (Find(answer.RootElement, "error") is not { ValueKind: JsonValueKind.Object } error)
            {
                return answer;
            }

            var (code, text) = (GetText(Find(error, "code")) ?? "", GetText(Find(error, "info")) ?? "");
            answer.Dispose();
            return BusyCodes.Contains(code) ? null : throw new FilmDirectoryException(GetFailureText(text.Length > 0 ? text : code));
        }
        catch (OperationCanceledException exc) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FilmDirectoryException(Loc.T("Wikidata не отвечает. Повторите поиск позже.", "Wikidata does not answer. Repeat the search later."), exc);
        }
        catch (HttpRequestException exc)
        {
            throw new FilmDirectoryException(Loc.T("Нет связи с Wikidata. Проверьте подключение к интернету.", "There is no connection with Wikidata. Check the internet connection."), exc);
        }
        catch (JsonException exc)
        {
            throw new FilmDirectoryException(GetFailureText("JSON"), exc); // For example, a page of a public Wi-Fi network
        }
    }

    private static string GetFailureText(string reason) => Loc.T($"Wikidata вернула ошибку: {reason}", $"Wikidata has returned an error: {reason}");

    private static IEnumerable<string> GetLanguages(string language) => new[] { language, EnglishLanguage, CommonLanguage }.Distinct();

    /// <summary>
    /// Name of the language written in its usual alphabet.
    /// </summary>
    private static string GetSample(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language).NativeName;
        }
        catch (CultureNotFoundException)
        {
            return language;
        }
    }

    #endregion

    #region Answers

    private static Film ReadFilm(JsonElement entity, string language)
    {
        // The first title is the original one, others are often its translations. A Japanese title is followed by the one used in other countries
        var originals = GetValues(entity, TitleProperty).ToArray();
        string[] titles = [.. originals.Select(title => GetTitle(GetText(Find(title, "text")))).OfType<string>()];

        return new Film
        {
            LocalTitle = GetTitle(GetTerm("labels")),
            OriginalTitle = titles.FirstOrDefault(),
            EnglishTitle = GetTitle(GetText(Find(entity, "labels", EnglishLanguage, "value"))) ?? GetTitle(GetText(Find(entity, "labels", CommonLanguage, "value"))),
            OtherTitles =
            [
                .. Enumerate(Find(entity, "aliases", language)).Select(alias => GetTitle(GetText(Find(alias, "value")))).OfType<string>()
                    .Concat(titles.Skip(1))
                    .DistinctBy(FilmTitle.GetKey)
            ],
            IsNative = originals.Length > 0 && GetText(Find(originals[0], "language")) == language,
            Year = GetYear(PublicationDateProperty) ?? GetYear(StartDateProperty),
            Description = GetTerm("descriptions") ?? GetText(Find(entity, "descriptions", EnglishLanguage, "value")),
            Popularity = Find(entity, "sitelinks") is { ValueKind: JsonValueKind.Object } links ? links.EnumerateObject().Count() : 0
        };

        string? GetTerm(string kind) => GetText(Find(entity, kind, language, "value"));

        int? GetYear(string property) => GetValues(entity, property)
            .Where(value => GetNumber(Find(value, "precision")) >= YearPrecision)
            .Select(value => YearRegex().Match(GetText(Find(value, "time")) ?? ""))
            .Where(match => match.Success)
            .Select(match => (int?)int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .Min();
    }

    /// <summary>
    /// Gets values of a property except those which are known to be wrong. The preferred value is the first.
    /// </summary>
    private static IEnumerable<JsonElement> GetValues(JsonElement entity, string property) => Enumerate(Find(entity, "claims", property))
        .Where(statement => GetText(Find(statement, "rank")) != "deprecated")
        .OrderByDescending(statement => GetText(Find(statement, "rank")) == "preferred")
        .Select(statement => Find(statement, "mainsnak", "datavalue", "value"))
        .Where(value => value.ValueKind == JsonValueKind.Object);

    /// <summary>
    /// Removes a note of the encyclopedia. Returns null if there is no title or it cannot be typed.
    /// </summary>
    private static string? GetTitle(string? text) => text != null && RemoveNote(text) is var title && CanBeTyped(title) ? title : null;

    /// <summary>
    /// "Муха (фильм, 1958)" is a name of an article, not of the film.
    /// </summary>
    private static string RemoveNote(string title) => NoteRegex().Replace(title, "").Trim();

    /// <summary>
    /// Is the title written in Latin or Cyrillic letters. Players will not type a Japanese or an Arabic one. Uzbek letters "oʻ" and "gʻ" contain a special apostrophe.
    /// </summary>
    private static bool CanBeTyped(string title) =>
        title.Any(char.IsLetterOrDigit) && title.Where(char.IsLetter).All(letter => letter is < '\u0250' or '\u02BB' or '\u02BC' or >= '\u0400' and <= '\u052F' or >= '\u1E00' and <= '\u1EFF');

    /// <summary>
    /// Finds a nested value. Undefined if there is no such value: empty objects are returned by the service as arrays.
    /// </summary>
    private static JsonElement Find(JsonElement element, params ReadOnlySpan<string> path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return default;
            }
        }

        return element;
    }

    private static IEnumerable<JsonElement> Enumerate(JsonElement element) => element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : [];

    private static string? GetText(JsonElement element) => element.ValueKind == JsonValueKind.String ? element.GetString() : null;

    private static int? GetNumber(JsonElement element) => element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number) ? number : null;

    private static string[] GetTexts(JsonElement element) => [.. Enumerate(element).Select(GetText).OfType<string>()];

    #endregion

    /// <summary>
    /// Characters which would finish the quoted text of the request or its language.
    /// </summary>
    [GeneratedRegex("""["\\@]""")]
    private static partial Regex QuoteRegex();

    /// <summary>
    /// Characters with a special meaning in a request without quotes.
    /// </summary>
    [GeneratedRegex("""[~*?:|(){}\[\]^!<>#/]|&&""")]
    private static partial Regex OperatorRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();

    [GeneratedRegex(@"\s*\((?:[^()]*\b(?:фильм|мультфильм|телефильм|сериал|телесериал|мультсериал|мини-сериал|аниме|film|movie|series|miniseries|TV)\b[^()]*|\d{4})\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NoteRegex();

    [GeneratedRegex(@"^\+?(\d{4})-")]
    private static partial Regex YearRegex();
}
