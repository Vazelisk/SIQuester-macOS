using NUnit.Framework;
using SIQuester.Mac.Services.Spelling;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Dictionaries of Windows. They show how the application behaves with real dictionaries: there are no Macs on the computers of developers.
/// </summary>
/// <remarks>
/// https://learn.microsoft.com/windows/win32/api/spellcheck/
/// </remarks>
internal sealed class WindowsSpellingEngine : ISpellingEngine
{
    private static readonly Guid FactoryId = new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC");

    private static readonly (string Language, string Tag)[] Tags = [(SpellingLanguages.Russian, "ru-RU"), (SpellingLanguages.English, "en-US")];

    private readonly Dictionary<string, ISpellChecker> _checkers = [];

    /// <summary>
    /// Creates the engine. Returns null if there are no Russian and English dictionaries on the computer.
    /// </summary>
    public static WindowsSpellingEngine? TryCreate()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            var engine = new WindowsSpellingEngine();
            return engine._checkers.Count == Tags.Length ? engine : null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// Uses real dictionaries in the application which is started after that. Skips the test if there are no dictionaries.
    /// </summary>
    public static void Install()
    {
        if (TryCreate() is not { } engine)
        {
            Assert.Ignore("There are no dictionaries on this computer");
            return;
        }

        SpellingService.EngineFactory = () => engine;
    }

    [SupportedOSPlatform("windows")]
    private WindowsSpellingEngine()
    {
        var factory = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(FactoryId, true)!)!;

        foreach (var (language, tag) in Tags)
        {
            if (factory.IsSupported(tag))
            {
                _checkers[language] = factory.CreateSpellChecker(tag);
            }
        }
    }

    public IReadOnlyCollection<string> Languages => _checkers.Keys;

    public bool IsCorrect(string word, string language) => _checkers[language].Check(word).Next(out _) != 0;

    public IReadOnlyList<string> GetSuggestions(string word, string language)
    {
        var words = _checkers[language].Suggest(word);
        var result = new List<string>();
        var buffer = new string[1];

        while (words.Next(1, buffer, IntPtr.Zero) == 0)
        {
            result.Add(buffer[0]);
        }

        return result;
    }

    /// <summary>
    /// Tests must not change the dictionary of the user, so the word is accepted only by this engine.
    /// </summary>
    public void Learn(string word) => Ignore(word);

    public void Ignore(string word)
    {
        foreach (var checker in _checkers.Values)
        {
            checker.Ignore(word);
        }
    }

    public void Dispose() => _checkers.Clear();

    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        IEnumString SupportedLanguages { get; }

        [return: MarshalAs(UnmanagedType.Bool)]
        bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag);

        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        string LanguageTag { [return: MarshalAs(UnmanagedType.LPWStr)] get; }

        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);

        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);

        void Add([MarshalAs(UnmanagedType.LPWStr)] string word);

        void Ignore([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        /// <returns>Zero when there is an error in the text.</returns>
        [PreserveSig]
        int Next([MarshalAs(UnmanagedType.IUnknown)] out object? value);
    }
}
