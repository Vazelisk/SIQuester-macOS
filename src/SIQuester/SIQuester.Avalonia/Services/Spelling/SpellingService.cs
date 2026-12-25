using Avalonia.Threading;
using SIQuester.Model;
using System.ComponentModel;
using System.Runtime.Versioning;

namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Checks words with dictionaries of the operating system. It is used only in the UI thread, as the system requires.
/// </summary>
/// <remarks>
/// A failure of native code terminates the application. If it happened every time, the user could not even click the same field.
/// So a file says whether the system is performing a request, see <see cref="RequestMarker" />. If the previous session was terminated by a request, or the user had
/// to close the application which was waiting for an answer, spell checking is turned off, and only the user can turn it on again.
/// </remarks>
internal sealed class SpellingService : IDisposable
{
    private const int MaxSuggestions = 6;

    /// <summary>
    /// Protects the memory from an endless session. There are several thousand different words in a usual package.
    /// </summary>
    private const int MaxCachedWords = 200_000;

    /// <summary>
    /// A dictionary is used only if it distinguishes these words.
    /// </summary>
    private static readonly (string Language, string Word, string Mistake)[] Samples =
    [
        (SpellingLanguages.Russian, "привет", "привтет"),
        (SpellingLanguages.English, "hello", "helllo")
    ];

    private readonly AppSettings _settings;
    private readonly Dictionary<(string Word, string Language), bool> _knownWords = [];
    private readonly HashSet<string> _acceptedWords = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyCollection<string> _languages = [];
    private ISpellingEngine? _engine;
    private RequestMarker? _marker;
    private bool _isUnavailable;
    private bool _isDisposed;

    /// <summary>
    /// Creates dictionaries of the operating system. Null when it has none: then nothing is checked and the setting is hidden. Replaced in tests.
    /// </summary>
    internal static Func<ISpellingEngine>? EngineFactory { get; set; } = OperatingSystem.IsMacOS() ? CreateMacEngine : null;

    /// <summary>
    /// File which remembers that the system is performing a request.
    /// </summary>
    internal static string MarkerFile => Path.Combine(AppEnvironment.DataFolder, "spelling.started");

    [SupportedOSPlatform("macos")]
    private static MacSpellingEngine CreateMacEngine() => new();

    public SpellingService(AppSettings settings)
    {
        _settings = settings;
        _settings.PropertyChanged += Settings_PropertyChanged;
    }

    /// <summary>
    /// Raised when texts must be checked again: the setting or the dictionary has been changed.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Can spelling be checked on this computer.
    /// </summary>
    public bool IsAvailable => EngineFactory != null && !_isUnavailable;

    /// <summary>
    /// Are words being checked now.
    /// </summary>
    public bool IsEnabled => _engine != null && _settings.SpellChecking;

    /// <summary>
    /// Would a crash at this moment be noticed at the next start.
    /// </summary>
    internal bool IsRequestMarked => _marker?.IsSet == true;

    #region Start

    /// <summary>
    /// Loads dictionaries. It can take a few hundred milliseconds, so the application calls it when it is idle.
    /// </summary>
    public void Start()
    {
        if (!_settings.SpellChecking || EngineFactory == null)
        {
            return;
        }

        if (RequestMarker.IsLeft(MarkerFile))
        {
            Log("The previous session was terminated by dictionaries of the system. Spell checking is turned off, it can be turned on in the settings");
            _settings.SpellChecking = false;
            return;
        }

        LoadEngine();
    }

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppSettings.SpellChecking))
        {
            return;
        }

        if (_settings.SpellChecking && _engine == null)
        {
            // Posted: the check box is drawn before the dictionaries are loaded
            Dispatcher.UIThread.Post(LoadEngine, DispatcherPriority.Background);
        }

        Changed?.Invoke();
    }

    private void LoadEngine()
    {
        if (_engine != null || _isDisposed || !_settings.SpellChecking || EngineFactory is not { } createEngine)
        {
            return;
        }

        try
        {
            _marker ??= RequestMarker.TryOpen(MarkerFile);

            Execute(() =>
            {
                _engine = createEngine();
                _languages = [.. Samples.Where(sample => IsReliable(_engine, sample.Language, sample.Word, sample.Mistake)).Select(sample => sample.Language)];
            });
        }
        catch (Exception exc)
        {
            TurnOff(exc.ToString());
            return;
        }

        if (_languages.Count == 0)
        {
            TurnOff("There are no Russian and English dictionaries");
            return;
        }

        _isUnavailable = false;

        // The smoke test of the application looks for this line
        FileLog.Write("Information", nameof(SpellingService), $"Spelling: {string.Join(", ", _languages)}");
        Changed?.Invoke();
    }

    /// <summary>
    /// Performs requests to the system: all of them can terminate the application.
    /// </summary>
    private void Execute(Action request)
    {
        if (_marker == null)
        {
            request();
        }
        else
        {
            _marker.Execute(request);
        }
    }

    /// <summary>
    /// Closes dictionaries. An error is not important: they are not used any more.
    /// </summary>
    private void CloseEngine()
    {
        if (_engine is { } engine)
        {
            _engine = null;

            try
            {
                Execute(engine.Dispose);
            }
            catch (Exception exc)
            {
                Log(exc.Message);
            }
        }

        _marker?.Dispose();
        _marker = null;
    }

    /// <summary>
    /// Does the dictionary work. Otherwise all words would be underlined.
    /// </summary>
    private static bool IsReliable(ISpellingEngine engine, string language, string word, string mistake)
    {
        if (!engine.Languages.Contains(language) || !engine.IsCorrect(word, language) || engine.IsCorrect(mistake, language))
        {
            return false;
        }

        engine.GetSuggestions(mistake, language); // This request must be tried too: it is better to stop now than when the user opens a menu
        return true;
    }

    /// <summary>
    /// Stops checking until the application is restarted.
    /// </summary>
    private void TurnOff(string reason)
    {
        Log(reason);
        _isUnavailable = true;
        CloseEngine();
        Changed?.Invoke();
    }

    private static void Log(string message) => FileLog.Write("Warning", nameof(SpellingService), message);

    #endregion

    #region Words

    /// <summary>
    /// Is the word written correctly. Words are accepted when there is no dictionary for them.
    /// </summary>
    public bool IsKnown(string word, string language)
    {
        if (!IsEnabled || !_languages.Contains(language))
        {
            return true;
        }

        if (!_knownWords.TryGetValue((word, language), out var isKnown))
        {
            if (_knownWords.Count >= MaxCachedWords)
            {
                _knownWords.Clear();
            }

            isKnown = _acceptedWords.Contains(word) || Request(engine => IsKnown(engine, ToDictionaryForm(word), language), true);
            _knownWords[(word, language)] = isKnown;
        }

        return isKnown;
    }

    private static bool IsKnown(ISpellingEngine engine, string word, string language) =>
        engine.IsCorrect(word, language)
        || language == SpellingLanguages.Russian && GetOtherSpellings(word).Any(spelling => spelling != word && engine.IsCorrect(spelling, language));

    /// <summary>
    /// Gets corrections of the word, the best one is the first.
    /// </summary>
    public IReadOnlyList<string> GetSuggestions(string word, string language)
    {
        var form = ToDictionaryForm(word);

        return
        [
            .. Request(engine => engine.GetSuggestions(form, language), [])
                .Where(suggestion => suggestion.Length > 0 && suggestion != form)
                .Select(suggestion => CopyCase(word, suggestion))
                .Distinct()
                .Take(MaxSuggestions)
        ];
    }

    /// <summary>
    /// Adds the word to the dictionary of the user. It is common for all applications.
    /// </summary>
    public void Learn(string word) => Accept(word, (engine, form) => engine.Learn(form));

    /// <summary>
    /// Accepts the word until the application is closed.
    /// </summary>
    public void Ignore(string word) => Accept(word, (engine, form) => engine.Ignore(form));

    private void Accept(string word, Action<ISpellingEngine, string> request)
    {
        Request(engine =>
        {
            request(engine, ToDictionaryForm(word));
            return true;
        }, false);

        // The system can apply the word with a delay, but the user must see the result at once
        _acceptedWords.Add(word);

        foreach (var (unknownWord, _) in _knownWords.Where(item => !item.Value).ToArray())
        {
            _knownWords.Remove(unknownWord);
        }

        Changed?.Invoke();
    }

    private T Request<T>(Func<ISpellingEngine, T> request, T defaultResult)
    {
        Dispatcher.UIThread.VerifyAccess();

        if (_engine is not { } engine)
        {
            return defaultResult;
        }

        try
        {
            var result = defaultResult;
            Execute(() => result = request(engine));
            return result;
        }
        catch (Exception exc)
        {
            TurnOff(exc.ToString());
            return defaultResult;
        }
    }

    /// <summary>
    /// Dictionaries do not contain names in upper case: "МОСКВА" is "Москва".
    /// </summary>
    private static string ToDictionaryForm(string word) => IsUpper(word) ? word[..1] + word[1..].ToLowerInvariant() : word;

    /// <summary>
    /// Makes the correction look like the corrected word: "Превет" is replaced with "Привет".
    /// </summary>
    internal static string CopyCase(string source, string word) =>
        IsUpper(source) ? word.ToUpperInvariant() : char.IsUpper(source[0]) ? char.ToUpperInvariant(word[0]) + word[1..] : word;

    private static bool IsUpper(string word) => word.Length > 1 && word == word.ToUpperInvariant();

    /// <summary>
    /// Letters "е" and "ё" are interchangeable, but a dictionary can contain only one of the spellings.
    /// </summary>
    private static IEnumerable<string> GetOtherSpellings(string word)
    {
        const int maxLetters = 4;
        var letters = word.ToLowerInvariant().Index().Where(letter => letter.Item is 'е' or 'ё').Select(letter => letter.Index).Take(maxLetters).ToArray();

        for (var mask = 0; mask < 1 << letters.Length; mask++)
        {
            var spelling = word.ToCharArray();

            for (var i = 0; i < letters.Length; i++)
            {
                var letter = (mask & 1 << i) == 0 ? 'е' : 'ё';
                spelling[letters[i]] = char.IsUpper(word[letters[i]]) ? char.ToUpperInvariant(letter) : letter;
            }

            yield return new string(spelling);
        }
    }

    #endregion

    public void Dispose()
    {
        _isDisposed = true;
        _settings.PropertyChanged -= Settings_PropertyChanged;
        CloseEngine();
    }
}
