namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Defines dictionaries which check single words. An engine is used only in the UI thread.
/// </summary>
internal interface ISpellingEngine : IDisposable
{
    /// <summary>
    /// Languages of available dictionaries, see <see cref="SpellingLanguages" />.
    /// </summary>
    IReadOnlyCollection<string> Languages { get; }

    /// <summary>
    /// Does the dictionary contain the word. A word with a hyphen can be unknown even if both its parts are known.
    /// </summary>
    bool IsCorrect(string word, string language);

    /// <summary>
    /// Gets similar words. The best one is the first.
    /// </summary>
    IReadOnlyList<string> GetSuggestions(string word, string language);

    /// <summary>
    /// Adds the word to the dictionary of the user.
    /// </summary>
    void Learn(string word);

    /// <summary>
    /// Accepts the word until the application is closed.
    /// </summary>
    void Ignore(string word);
}

/// <summary>
/// Languages which can be checked. A language is selected by the alphabet of the word.
/// </summary>
internal static class SpellingLanguages
{
    public const string Russian = "ru";
    public const string English = "en";
}
