using SIQuester.Mac.Services.Spelling;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Small dictionary: all words are correct except the listed misprints.
/// </summary>
internal sealed class FakeSpellingEngine : ISpellingEngine
{
    private static readonly Dictionary<string, string[]> Misprints = new(StringComparer.OrdinalIgnoreCase)
    {
        // The application checks dictionaries with these words
        ["привтет"] = ["привет"],
        ["helllo"] = ["hello"],

        ["превет"] = ["привет", "приветы", "привита", "примет", "предмет", "превед", "превесит", "прервет"],
        ["малчик"] = ["мальчик"],
        ["филльм"] = ["фильм", "фильма"],
        ["карова"] = ["корова"],
        ["россии"] = ["России"],
        ["ведмедь"] = [],
        ["hoome"] = ["home"],
    };

    /// <summary>
    /// Requested words in the order of requests.
    /// </summary>
    public List<string> Requests { get; } = [];

    public List<string> Learned { get; } = [];

    public List<string> Ignored { get; } = [];

    public bool IsDisposed { get; private set; }

    /// <summary>
    /// Called before every request.
    /// </summary>
    public Action<string>? Requesting { get; set; }

    /// <summary>
    /// Additional unknown words.
    /// </summary>
    public HashSet<string> UnknownWords { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Words which are known only with another letter: "е" or "ё".
    /// </summary>
    public HashSet<string> UnknownSpellings { get; } = [];

    public IReadOnlyCollection<string> Languages { get; init; } = [SpellingLanguages.Russian, SpellingLanguages.English];

    /// <summary>
    /// Uses new dictionaries in the application which is started after that.
    /// </summary>
    public static FakeSpellingEngine Install()
    {
        var engine = new FakeSpellingEngine();
        SpellingService.EngineFactory = () => engine;
        return engine;
    }

    /// <summary>
    /// Returns the usual state of tests: there are no dictionaries.
    /// </summary>
    public static void Uninstall()
    {
        SpellingService.EngineFactory = null;
        File.Delete(Path.Combine(TestEnvironment.DataFolder, Path.GetFileName(SpellingService.MarkerFile)));
    }

    private void Request(string word)
    {
        Requesting?.Invoke(word);
        Requests.Add(word);
    }

    public bool IsCorrect(string word, string language)
    {
        Request(word);
        var spelling = word.Replace('ё', 'е');
        return !Misprints.ContainsKey(spelling) && !UnknownWords.Contains(spelling) && !UnknownSpellings.Contains(word);
    }

    public IReadOnlyList<string> GetSuggestions(string word, string language)
    {
        Request(word);
        return Misprints.GetValueOrDefault(word) ?? [];
    }

    public void Learn(string word)
    {
        Request(word);
        Learned.Add(word);
    }

    public void Ignore(string word)
    {
        Request(word);
        Ignored.Add(word);
    }

    public void Dispose() => IsDisposed = true;
}
