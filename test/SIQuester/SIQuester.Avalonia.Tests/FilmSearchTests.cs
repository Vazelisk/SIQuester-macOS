using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Tools.Frames;
using System.Net;
using System.Text.Json.Nodes;
using System.Web;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Answers made of film titles.
/// </summary>
internal sealed class FilmAnswersTests
{
    /// <summary>
    /// New answers are marked with "*", answers which are only offered with "?".
    /// </summary>
    private static string Describe(IEnumerable<FilmAnswer> answers) => string.Join('|', answers.Select(answer => $"{(answer.IsUseful ? "" : "?")}{answer.Text}{(answer.IsNew ? "*" : "")}"));

    [TestCase("", true, "Муха (1986)*|Муха*|The Fly*")]
    [TestCase("", false, "Муха*|The Fly*")]
    [TestCase("Муха", true, "Муха (1986)*|Муха|The Fly*")]
    [TestCase("Муха", false, "Муха|The Fly*")]
    [TestCase("Муха (1986)", true, "Муха (1986)|Муха*|The Fly*")]
    [TestCase("Муха (1986)", false, "Муха*|The Fly*")]
    [TestCase("Муха (1985)", true, "Муха (1985)|Муха*|The Fly*", Description = "The author knows the year better")]
    [TestCase("муха", false, "Муха|The Fly*")]
    [TestCase("муха (1986)|Муха", true, "муха (1986)|Муха|The Fly*")]
    [TestCase("The Fly", false, "The Fly|Муха*")]
    [TestCase("Муха / The Fly", false, "Муха|The Fly")]
    [TestCase("Мухи|| Муха |Насекомое", false, "Мухи|Муха|Насекомое|The Fly*", Description = "Answers of the author keep their order")]
    [TestCase("The Fly (1986)|Муха (1986)", true, "The Fly (1986)|The Fly*|Муха (1986)|Муха*", Description = "Players do not name the year")]
    [TestCase("Мухи", true, "Мухи (1986)*|Мухи|Муха*|The Fly*")]
    public void Titles_AreAdded(string answers, bool hasYear, string expected) =>
        Assert.That(Describe(FilmAnswers.Create(answers.Split('|'), FakeFilmDirectory.Fly, hasYear)), Is.EqualTo(expected));

    [Test]
    public void RareTitles_AreOnlyOffered()
    {
        Assert.That(Describe(FilmAnswers.Create(["Тоторо"], FakeFilmDirectory.Totoro, false)), Is.EqualTo("Тоторо|Мой сосед Тоторо*|My Neighbor Totoro*|?Наш сосед Тоторо*|?Тоторо 3D*"));
        Assert.That(Describe(FilmAnswers.Create(["Наш сосед Тоторо"], FakeFilmDirectory.Totoro, false)), Is.EqualTo("Наш сосед Тоторо|Мой сосед Тоторо*|My Neighbor Totoro*|?Тоторо 3D*"));
        Assert.That(Describe(FilmAnswers.Create([], FakeFilmDirectory.Leviathan, true)), Is.EqualTo("Левиафан (2014)*|Левиафан*|?Leviathan*"), "Nobody will name a Russian film in English");
    }

    [Test]
    public void YearIsNotAdded_WhenItIsUnknown() =>
        Assert.That(Describe(FilmAnswers.Create(["Муха"], FakeFilmDirectory.Fly with { Year = null }, true)), Is.EqualTo("Муха|The Fly*"));

    [TestCase("Муха (1986)|The Fly", "Муха", 1986)]
    [TestCase("|Рио / RIO", "Рио", null)]
    [TestCase("1984", "1984", null)]
    [TestCase("(1984)", "(1984)", null)]
    [TestCase("2001: A Space Odyssey (1968)", "2001: A Space Odyssey", 1968)]
    [TestCase("", "", null)]
    public void Query_IsTakenFromTheFirstAnswer(string answers, string title, int? year) => Assert.That(FilmAnswers.GetQuery(answers.Split('|')), Is.EqualTo((title, year)));
}

/// <summary>
/// Search without the window.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FilmSearchViewModelTests
{
    /// <summary>
    /// The program offers "uz" without a country.
    /// </summary>
    [TestCase("ru-RU", "ru")]
    [TestCase("sr-RS", "sr")]
    [TestCase("uz", "uz")]
    [TestCase("other", "ru")]
    [TestCase("", "ru")]
    [TestCase(null, "ru")]
    public async Task Language_IsTakenFromThePackage(string? language, string expected)
    {
        var directory = new FakeFilmDirectory();
        await new FilmSearchViewModel(directory, ["Муха"], language).SearchAsync();
        Assert.That(directory.Requests.Single().Language, Is.EqualTo(expected));
    }

    private static string Describe(FilmSearchViewModel viewModel) => string.Join('|', viewModel.Answers.Select(answer => (answer.IsChecked ? "" : "-") + answer.Text));

    /// <summary>
    /// The English title is useless for the Russian film, but it is the original title of the American one.
    /// </summary>
    [Test]
    public async Task UselessTitle_IsUseful_ForAnotherFilm()
    {
        var american = new Film { LocalTitle = "Левиафан", OriginalTitle = "Leviathan", EnglishTitle = "Leviathan", Year = 1989 };
        var viewModel = new FilmSearchViewModel(new FakeFilmDirectory { Films = { american } }, ["Левиафан"], "ru-RU");
        await viewModel.SearchAsync();
        Assert.That(Describe(viewModel), Is.EqualTo("Левиафан|-Leviathan"));
        viewModel.SelectedFilm = viewModel.Films[1];
        Assert.That(Describe(viewModel), Is.EqualTo("Левиафан (1989)|Левиафан|Leviathan"));
    }

    [Test]
    public async Task SelectedTitle_StaysSelected_WhenTheYearIsAdded()
    {
        var viewModel = new FilmSearchViewModel(new FakeFilmDirectory(), ["Мой сосед Тоторо"], "ru-RU");
        await viewModel.SearchAsync();
        viewModel.Answers.Single(answer => answer.Text == "Наш сосед Тоторо").IsChecked = true;
        viewModel.HasYear = true;
        Assert.That(Describe(viewModel), Is.EqualTo("Мой сосед Тоторо (1988)|Мой сосед Тоторо|My Neighbor Totoro|Наш сосед Тоторо|-Тоторо 3D"));
    }
}

/// <summary>
/// Requests to Wikidata and its real answers. Data of Wikidata are distributed under CC0.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WikidataClientTests
{
    private static readonly JsonNode Data = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "wikidata.json")))!;

    private const string Busy = """{"error":{"code":"cirrussearch-too-busy-error","info":"Search is currently too busy. Please try again later."}}""";

    /// <summary>
    /// Returns saved answers.
    /// </summary>
    private sealed class FakeWikidata : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        /// <summary>
        /// Search queries.
        /// </summary>
        public IReadOnlyList<string> Queries => [.. Requests.Select(request => HttpUtility.ParseQueryString(request.RequestUri!.Query)["gsrsearch"]).OfType<string>()];

        /// <summary>
        /// Answers which are returned before the usual ones.
        /// </summary>
        public Queue<Func<HttpResponseMessage>> Failures { get; } = [];

        /// <summary>
        /// Number of searches without a result.
        /// </summary>
        public int EmptyCount { get; set; }

        public static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            cancellationToken.ThrowIfCancellationRequested();

            if (Failures.TryDequeue(out var failure))
            {
                return Task.FromResult(failure());
            }

            var parameters = HttpUtility.ParseQueryString(request.RequestUri!.Query);

            if (parameters["action"] == "wbgetentities")
            {
                var entities = parameters["ids"]!.Split('|').Select(id => KeyValuePair.Create(id, (JsonNode?)Data["entities"]![id]!.DeepClone()));
                return Task.FromResult(Json(new JsonObject { ["entities"] = new JsonObject(entities), ["success"] = 1 }.ToJsonString()));
            }

            var search = EmptyCount-- > 0 ? null : Data["searches"]!.AsObject().FirstOrDefault(pair => parameters["gsrsearch"]!.Contains(pair.Key.Split(' ')[0], StringComparison.OrdinalIgnoreCase)).Value;
            return Task.FromResult(Json(search?.ToJsonString() ?? """{"batchcomplete":true}"""));
        }
    }

    private static (WikidataClient Client, FakeWikidata Service) Create()
    {
        var service = new FakeWikidata();
        return (new WikidataClient(service) { RetryDelays = [TimeSpan.Zero, TimeSpan.Zero] }, service);
    }

    private static Task<IReadOnlyList<Film>> FindAsync(WikidataClient client, string title, int? year = null, string language = "ru") => client.FindAsync(title, year, language, CancellationToken.None);

    [Test]
    public async Task Films_AreSorted_ByTitleAndPopularity()
    {
        var (client, service) = Create();
        var films = await FindAsync(client, "муха");
        Assert.That(films.Select(film => $"{film.Title} {film.Year}"), Is.EqualTo(new[] { "Муха 1986", "Муха 2012", "Муха 1958", "Муха 2008", "Муха 2 1989", "Зайчонок и муха 1977", "Весенняя муха 1986" }));
        Assert.That(service.Requests, Has.Count.EqualTo(2));

        films = await FindAsync(client, "Муха", 1958);
        Assert.That((films[0].Year, films[0].Description), Is.EqualTo((1958, "фильм ужасов США 1958 года")));
        films = await FindAsync(client, "Муха", 2009);
        Assert.That(films[0].Year, Is.EqualTo(2008), "The author can be mistaken by one year");
        films = await FindAsync(client, "Муха", 1988);
        Assert.That((films[0].Title, films[0].Year), Is.EqualTo(("Муха 2", 1989)), "The year is more important than the same title");
        films = await FindAsync(client, "Муха", 1987);
        Assert.That((films[0].Title, films[0].Year), Is.EqualTo(("Муха", 1986)));
    }

    [Test]
    public async Task Titles_AreRead()
    {
        var (client, _) = Create();
        var films = await FindAsync(client, "Муха");
        Assert.That(films[0], Is.EqualTo(new Film { LocalTitle = "Муха", OriginalTitle = "The Fly", EnglishTitle = "The Fly", OtherTitles = films[0].OtherTitles, Year = 1986, Description = "фильм 1986 года", Popularity = 47 }));

        var indian = films.Single(film => film.Year == 2012);
        Assert.That((indian.OriginalTitle, indian.EnglishTitle, indian.IsNative), Is.EqualTo(((string?)null, "Eega", false)), "Nobody can type a title in Telugu");

        var russian = films.Single(film => film.Year == 2008);
        Assert.That((russian.OriginalTitle, russian.IsNative), Is.EqualTo(("Муха", true)));
        Assert.That(russian.OtherTitles, Is.EqualTo(new[] { "Муха" }), "«Муха (фильм, 2008)» is a name of an article");

        var totoro = (await FindAsync(client, "Мой сосед Тоторо")).Single();
        Assert.That((totoro.LocalTitle, totoro.OriginalTitle, totoro.EnglishTitle), Is.EqualTo(("Мой сосед Тоторо", "My Neighbor Totoro", "My Neighbor Totoro")), "The first title is Japanese");
        Assert.That(totoro.OtherTitles, Does.Contain("Наш сосед Тоторо"));

        Assert.That((await FindAsync(client, "Левиафан")).Select(film => (film.Year, film.IsNative)), Is.EqualTo(new[] { (2014, true), (1989, false) }));
    }

    /// <summary>
    /// Clients without a name and an address are allowed to send only 10 requests a minute.
    /// </summary>
    [Test]
    public async Task Requests_ContainOnlyTheTitle()
    {
        var (client, service) = Create();
        await FindAsync(client, "Муха");
        Assert.That(service.Queries.Single(), Does.StartWith("inlabel:\"Муха@ru,en,mul\" haswbstatement:P2603|P31=Q11424|"));

        foreach (var request in service.Requests)
        {
            Assert.That(request.RequestUri!.GetLeftPart(UriPartial.Path), Is.EqualTo("https://www.wikidata.org/w/api.php"));
            Assert.That(request.Headers.UserAgent.ToString(), Does.Match(@"^SIQuester-macOS/\d+\.\d+\.\d+ \(https://github\.com/[\w-]+/SIQuester-macOS\)$"));
            Assert.That(request.Headers.Select(header => header.Key), Is.EqualTo(new[] { "User-Agent" }));
        }
    }

    [TestCase("Муха \"2\" \\ @x", "inlabel:\"Муха 2 x@ru,en,mul\" ", "Муха 2 x ", "Муха~ 2 x ")]
    [TestCase("Кто? -Муха: (часть 1)", "inlabel:\"Кто? -Муха: (часть 1)@ru,en,mul\" ", "Кто Муха часть 1 ", "Кто Муха~ часть~ 1 ")]
    [TestCase("NOT ANOTHER MOVY", "inlabel:\"NOT ANOTHER MOVY@ru,en,mul\" ", "not ANOTHER MOVY ", "not ANOTHER~ MOVY~ ")]
    [TestCase("Рио --RIO (-2) && 3", "inlabel:\"Рио --RIO (-2) && 3@ru,en,mul\" ", "Рио RIO 2 3 ", "Рио RIO 2 3 ")]
    [TestCase("WALL·E", "inlabel:\"WALL·E@ru,en,mul\" ", "WALL·E ", "WALL·E~ ")]
    public async Task Search_IsRepeated_WithOtherConditions(string title, params string[] queries)
    {
        var (client, service) = Create();
        service.EmptyCount = 3;
        Assert.That(await FindAsync(client, title), Is.Empty);
        Assert.That(service.Queries.Select(query => query[..query.IndexOf("haswbstatement", StringComparison.Ordinal)]), Is.EqualTo(queries));
    }

    [Test]
    public async Task Misprints_AreCorrected_ByTheLastRequest()
    {
        var (client, service) = Create();
        service.EmptyCount = 2;
        Assert.That((await FindAsync(client, "Мой сосет Тоторо")).Single().Year, Is.EqualTo(1988));
    }

    [TestCase("")]
    [TestCase("  ")]
    [TestCase("\"")]
    public async Task NothingIsSent_WithoutTitle(string title)
    {
        var (client, service) = Create();
        Assert.That(await FindAsync(client, title), Is.Empty);
        Assert.That(service.Requests, Is.Empty);
    }

    [Test]
    public async Task BusyService_IsAskedAgain()
    {
        var (client, service) = Create();
        service.Failures.Enqueue(() => FakeWikidata.Json(Busy));
        Assert.That(await FindAsync(client, "Муха"), Is.Not.Empty);

        service.Failures.Enqueue(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        Assert.That(await FindAsync(client, "Муха"), Is.Not.Empty);

        service.Failures.Enqueue(() => FakeWikidata.Json(Busy));
        service.Failures.Enqueue(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        service.Failures.Enqueue(() => FakeWikidata.Json(Busy));
        Assert.That(() => FindAsync(client, "Муха"), Throws.TypeOf<FilmDirectoryException>().With.Message.EqualTo("Wikidata сейчас перегружена. Повторите поиск через минуту."));
    }

    private static IEnumerable<TestCaseData> GetFailures()
    {
        yield return new TestCaseData((Func<HttpResponseMessage>)(() => throw new HttpRequestException("No such host is known.")), "Нет связи с Wikidata. Проверьте подключение к интернету.").SetName("Failure_Offline");
        yield return new TestCaseData((Func<HttpResponseMessage>)(() => throw new TaskCanceledException()), "Wikidata не отвечает. Повторите поиск позже.").SetName("Failure_Timeout");
        yield return new TestCaseData((Func<HttpResponseMessage>)(() => FakeWikidata.Json("<html>Wi-Fi</html>")), "Wikidata вернула ошибку: JSON").SetName("Failure_StrangePage");
        yield return new TestCaseData((Func<HttpResponseMessage>)(() => new HttpResponseMessage(HttpStatusCode.Forbidden)), "Wikidata вернула ошибку: HTTP 403").SetName("Failure_Refusal");
        yield return new TestCaseData((Func<HttpResponseMessage>)(() => FakeWikidata.Json("""{"error":{"code":"x","info":"Unknown"}}""")), "Wikidata вернула ошибку: Unknown").SetName("Failure_Error");
    }

    [TestCaseSource(nameof(GetFailures))]
    public void Failures_AreExplained(Func<HttpResponseMessage> failure, string message)
    {
        var (client, service) = Create();
        service.Failures.Enqueue(failure);
        Assert.That(() => FindAsync(client, "Муха"), Throws.TypeOf<FilmDirectoryException>().With.Message.EqualTo(message));
    }

    [Test]
    public void Search_IsCancelled()
    {
        var (client, _) = Create();
        Assert.That(() => client.FindAsync("Муха", null, "ru", new CancellationToken(true)), Throws.InstanceOf<OperationCanceledException>());
    }

    /// <summary>
    /// The Uzbek letter "oʻ" is written with a special character.
    /// </summary>
    [Test]
    public async Task UzbekTitles_AreRead()
    {
        var (client, service) = Create();
        service.Failures.Enqueue(() => FakeWikidata.Json("""{"query":{"pages":[{"title":"Q1","index":1}]}}"""));
        service.Failures.Enqueue(() => FakeWikidata.Json("""{"entities":{"Q1":{"labels":{"uz":{"value":"Oʻrgimchak-odam"},"en":{"value":"Ant-Man"}}}}}"""));
        var film = (await FindAsync(client, "Ant-Man", language: "uz")).Single();
        Assert.That(film.LocalTitle, Is.EqualTo("Oʻrgimchak-odam"));
        Assert.That(FilmAnswers.Create(["O'rgimchak-odam"], film, false).Select(answer => answer.Text), Is.EqualTo(new[] { "O'rgimchak-odam", "Ant-Man" }), "An ordinary apostrophe is the same letter");
    }

    /// <summary>
    /// Empty objects are written as arrays, and any value can be absent.
    /// </summary>
    [Test]
    public async Task IncompleteFilms_AreRead()
    {
        var (client, service) = Create();
        service.Failures.Enqueue(() => FakeWikidata.Json("""{"query":{"pages":[{"title":"Q1","index":1},{"title":"Q2","index":2,"entityterms":[]},{"index":3}]}}"""));

        service.Failures.Enqueue(() => FakeWikidata.Json("""
            {"entities":{
                "Q1":{"labels":[],"aliases":[],"descriptions":[],"claims":[],"sitelinks":[]},
                "Q2":{"missing":true},
                "Q3":{"labels":{"mul":{"value":"Film"}},"claims":{"P1476":[{"mainsnak":{"snaktype":"somevalue"},"rank":"normal"}],
                    "P577":[{"rank":"deprecated","mainsnak":{"datavalue":{"value":{"time":"+1900-01-01T00:00:00Z","precision":9}}}},{"rank":"normal","mainsnak":{"datavalue":{"value":{"time":"+1990-00-00T00:00:00Z","precision":8}}}}],
                    "P580":[{"rank":"normal","mainsnak":{"datavalue":{"value":{"time":"+1995-00-00T00:00:00Z","precision":9}}}}]}}
            }}
            """));

        Assert.That((await FindAsync(client, "Муха")).Select(film => (film.Title, film.Year, film.Popularity)), Is.EqualTo(new[] { ("Film", (int?)1995, 0) }));
    }

    /// <summary>
    /// The real service. The test needs the internet, so it is executed only when the SIQ_ONLINE environment variable is set.
    /// </summary>
    [Test]
    public async Task RealService_Answers()
    {
        if (Environment.GetEnvironmentVariable("SIQ_ONLINE") is not { Length: > 0 })
        {
            Assert.Ignore("The network is not used");
        }

        var fly = (await FindAsync(WikidataClient.Default, "Муха", 1986))[0];
        Assert.That((fly.Title, fly.OriginalTitle, fly.Year), Is.EqualTo(("Муха", "The Fly", 1986)));
        Assert.That((await FindAsync(WikidataClient.Default, "The Fly", 1986))[0].LocalTitle, Is.EqualTo("Муха"));
        Assert.That((await FindAsync(WikidataClient.Default, "Мой сосет Тоторо")).Select(film => film.EnglishTitle), Does.Contain("My Neighbor Totoro"), "A misprint");
    }

    /// <summary>
    /// Compares titles found by the real service with answers written by the author of a package about films.
    /// </summary>
    [Test]
    public async Task RealService_KnowsAnswersOfRealPackage()
    {
        if (Environment.GetEnvironmentVariable("SIQ_ONLINE") is not { Length: > 0 })
        {
            Assert.Ignore("The network is not used");
        }

        using var document = SIDocument.Load(File.OpenRead(ToolInput.GetSample("full.siq")));
        var (equal, wider, other) = (0, 0, new List<string>());

        foreach (var question in document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Where(question => question.Right.Count > 0))
        {
            var viewModel = new FilmSearchViewModel(WikidataClient.Default, [question.Right[0]], "ru-RU");
            await viewModel.SearchAsync();
            var found = viewModel.Answers.Where(answer => answer.IsChecked).Select(answer => FilmTitle.GetKey(answer.Text)).ToHashSet();
            var offered = viewModel.Answers.Select(answer => FilmTitle.GetKey(answer.Text)).ToHashSet();
            var expected = question.Right.Select(FilmTitle.GetKey).ToHashSet();
            (equal, wider) = found.SetEquals(expected) ? (equal + 1, wider) : offered.IsSupersetOf(expected) ? (equal, wider + 1) : (equal, wider);

            if (!found.SetEquals(expected))
            {
                other.Add($"{string.Join('|', question.Right)} -> {string.Join('|', viewModel.Answers.Select(answer => (answer.IsChecked ? "" : "?") + answer.Text))}{viewModel.Message}");
            }

        }

        TestContext.Out.WriteLine($"equal {equal}, offered {wider}\n{string.Join('\n', other)}");
        Assert.That(equal, Is.GreaterThan(60));
    }
}
