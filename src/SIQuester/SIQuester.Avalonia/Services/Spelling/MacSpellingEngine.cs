using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static SIQuester.Mac.Services.Spelling.SpellCheckerNative;

namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Dictionaries of macOS. They are common for all applications: a word learned in Notes is known here too.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe class MacSpellingEngine : ISpellingEngine
{
    private const string BritishEnglish = "en_GB";

    private readonly IReadOnlyDictionary<string, IntPtr> _selectors;
    private readonly IntPtr _stringType;

    /// <summary>
    /// The only spell checker of the application. It is never released.
    /// </summary>
    private readonly IntPtr _checker;

    /// <summary>
    /// Ignored words belong to a document. One document is enough: they are ignored until the application is closed.
    /// </summary>
    private readonly nint _documentTag;

    /// <summary>
    /// Dictionaries of every language. A word is correct if any of them contains it: "colour", "color".
    /// </summary>
    private readonly Dictionary<string, string[]> _dictionaries = [];

    /// <exception cref="PlatformNotSupportedException">The system has no spell checker.</exception>
    public MacSpellingEngine()
    {
        using var pool = new Pool();

        _selectors = GetSelectors();
        _stringType = GetClass("NSString");

        var type = GetClass("NSSpellChecker");
        CreateSpellChecker(type);

        if (HasSharedSpellChecker(type, _selectors[nameof(HasSharedSpellChecker)]) == 0)
        {
            throw new PlatformNotSupportedException("The spell checker of the system is not available");
        }

        _checker = GetSharedSpellChecker(type, _selectors[nameof(GetSharedSpellChecker)]);
        _documentTag = CreateDocumentTag(type, _selectors[nameof(CreateDocumentTag)]);
        var names = ReadStrings(GetLanguages(_checker, _selectors[nameof(GetLanguages)]));

        foreach (var language in new[] { SpellingLanguages.Russian, SpellingLanguages.English })
        {
            // American English is called just "en", other dialects have codes of countries
            var main = names.FirstOrDefault(name => name == language) ?? names.FirstOrDefault(name => name.StartsWith(language, StringComparison.Ordinal) && name[language.Length] is '_' or '-');

            if (main != null)
            {
                _dictionaries[language] = language == SpellingLanguages.English && names.Contains(BritishEnglish) ? [main, BritishEnglish] : [main];
            }
        }
    }

    /// <summary>
    /// Creates the spell checker of the application. The system throws an exception here if the clipboard or a service of another program is damaged,
    /// and it would terminate the application: managed code cannot catch it. An operation does it: the exception would be thrown again only by its result.
    /// </summary>
    /// <remarks>
    /// Chromium catches this exception too: https://codereview.chromium.org/8883040.
    /// About the operation: https://developer.apple.com/documentation/foundation/nsinvocationoperation/result
    /// </remarks>
    private void CreateSpellChecker(IntPtr type)
    {
        var memory = AllocateOperation(GetClass("NSInvocationOperation"), _selectors[nameof(AllocateOperation)]);
        var operation = InitializeOperation(memory, _selectors[nameof(InitializeOperation)], type, _selectors[nameof(GetSharedSpellChecker)], 0);
        StartOperation(operation, _selectors[nameof(StartOperation)]);
        ReleaseOperation(operation, _selectors[nameof(ReleaseOperation)]);
    }

    public IReadOnlyCollection<string> Languages => _dictionaries.Keys;

    public bool IsCorrect(string word, string language)
    {
        using var pool = new Pool();
        var text = WriteString(word);

        foreach (var dictionary in _dictionaries[language])
        {
            if (CheckSpelling(_checker, _selectors[nameof(CheckSpelling)], text, 0, WriteString(dictionary), 0, _documentTag, null).Length == 0)
            {
                return true;
            }
        }

        return false;
    }

    public IReadOnlyList<string> GetSuggestions(string word, string language)
    {
        using var pool = new Pool();
        var range = new NativeRange(0, (nuint)word.Length);
        return ReadStrings(GetGuesses(_checker, _selectors[nameof(GetGuesses)], range, WriteString(word), WriteString(_dictionaries[language][0]), _documentTag));
    }

    public void Learn(string word)
    {
        using var pool = new Pool();
        LearnWord(_checker, _selectors[nameof(LearnWord)], WriteString(word));
    }

    public void Ignore(string word)
    {
        using var pool = new Pool();
        IgnoreWord(_checker, _selectors[nameof(IgnoreWord)], WriteString(word), _documentTag);
    }

    public void Dispose()
    {
        using var pool = new Pool();
        CloseDocument(_checker, _selectors[nameof(CloseDocument)], _documentTag);
    }

    /// <summary>
    /// Creates a string which lives until the end of the current pool.
    /// </summary>
    private IntPtr WriteString(string text)
    {
        fixed (char* characters = text)
        {
            return CreateString(_stringType, _selectors[nameof(CreateString)], characters, (nuint)text.Length);
        }
    }

    /// <summary>
    /// Reads an array of strings.
    /// </summary>
    private string[] ReadStrings(IntPtr array)
    {
        if (array == 0)
        {
            return [];
        }

        var result = new string[(int)GetCount(array, _selectors[nameof(GetCount)])];

        for (var i = 0; i < result.Length; i++)
        {
            var text = GetItem(array, _selectors[nameof(GetItem)], (nuint)i);
            result[i] = Marshal.PtrToStringUTF8(GetUtf8(text, _selectors[nameof(GetUtf8)])) ?? "";
        }

        return result;
    }
}
