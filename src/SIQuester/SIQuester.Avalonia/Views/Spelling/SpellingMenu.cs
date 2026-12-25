using Avalonia.Controls;
using Avalonia.Media;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Views.Spelling;

/// <summary>
/// Creates menu items for unknown words.
/// </summary>
internal static class SpellingMenu
{
    /// <summary>
    /// Creates corrections and commands of the dictionary.
    /// </summary>
    /// <param name="word">Unknown word.</param>
    /// <param name="language">Language of the word.</param>
    /// <param name="service">Dictionaries.</param>
    /// <param name="replace">Replaces the word with the selected correction.</param>
    public static IEnumerable<Control> CreateItems(string word, string language, SpellingService service, Action<string> replace)
    {
        var corrections = service.GetSuggestions(word, language);

        foreach (var correction in corrections)
        {
            var item = EditorUi.CreateMenuItem(correction, () => replace(correction));
            item.FontWeight = FontWeight.Bold;
            yield return item;
        }

        if (corrections.Count == 0)
        {
            yield return EditorUi.CreateMenuItem(Loc.T("Нет вариантов", "No suggestions"), () => { }, isEnabled: false);
        }

        yield return new Separator();
        yield return EditorUi.CreateMenuItem(Loc.T("Добавить в словарь", "Add to dictionary"), () => service.Learn(word));
        yield return EditorUi.CreateMenuItem(Loc.T("Пропустить", "Ignore"), () => service.Ignore(word));
    }
}
