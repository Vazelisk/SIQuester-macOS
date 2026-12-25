using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Views.Spelling;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Helps to see which words are underlined in text fields and to use context menus of these words.
/// </summary>
internal static class SpellingHost
{
    public static SpellingService Spelling => App.Current?.Spelling ?? throw new InvalidOperationException("Application is not created");

    /// <summary>
    /// Waits until dictionaries are loaded.
    /// </summary>
    public static Task WaitForDictionariesAsync(this AppHost host) => host.WaitAsync(() => Spelling.IsEnabled);

    /// <summary>
    /// Waits until the text of the focused field is checked.
    /// </summary>
    public static async Task WaitForSpellingAsync(this AppHost host)
    {
        await host.WaitAsync(() => SpellCheck.Current is { IsActive: false });
        await host.LayoutAsync();
    }

    public static TextPresenter GetPresenter(TextBox box) => box.FindDescendant<TextPresenter>() ?? throw new InvalidOperationException("The field is not shown");

    public static UnderlineLayer? GetLayer(TextBox box) => box.FindDescendant<UnderlineLayer>();

    /// <summary>
    /// Gets underlined parts of the text: they are found by places of underlines on the screen.
    /// </summary>
    public static string[] GetUnderlined(TextBox box)
    {
        if (GetLayer(box) is not { } layer)
        {
            return [];
        }

        var presenter = GetPresenter(box);

        return
        [
            .. layer.GetLines().Select(line =>
            {
                // Points are a bit inside of the word
                var (left, right) = (GetIndex(line.Left + 1), GetIndex(line.Right - 1) + 1);
                return presenter.Text![left..right];

                int GetIndex(double x) => presenter.TextLayout.HitTestPoint(layer.TranslatePoint(new Point(x, line.Y), presenter)!.Value).CharacterHit.FirstCharacterIndex;
            })
        ];
    }

    /// <summary>
    /// Gets the centre of the word on the screen.
    /// </summary>
    public static Point GetPoint(TextBox box, string word)
    {
        var presenter = GetPresenter(box);
        var start = presenter.Text?.IndexOf(word, StringComparison.Ordinal) ?? -1;

        if (start < 0)
        {
            throw new InvalidOperationException($"There is no \"{word}\" in \"{presenter.Text}\"");
        }

        var place = presenter.TextLayout.HitTestTextRange(start, word.Length).First();
        return presenter.TranslatePoint(place.Center + new Point(0, UnderlineLayer.GetTextTop(presenter)), TopLevel.GetTopLevel(box)!)!.Value;
    }

    public static async Task ClickAsync(this AppHost host, TopLevel window, Point point, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.MouseMove(point, modifiers);
        window.MouseDown(point, button, modifiers);

        if (window.IsVisible)
        {
            window.MouseUp(point, button, modifiers);
        }

        await host.LayoutAsync();
    }

    /// <summary>
    /// Opens the context menu of the word with the right mouse button.
    /// </summary>
    /// <returns>Captions of menu items. Separators are shown as "-".</returns>
    public static async Task<string[]> OpenMenuAsync(this AppHost host, TextBox box, string word)
    {
        await host.ClickAsync(TopLevel.GetTopLevel(box)!, GetPoint(box, word), MouseButton.Right);
        return GetMenu(box);
    }

    /// <summary>
    /// Gets visible items of the opened context menu.
    /// </summary>
    public static string[] GetMenu(TextBox box)
    {
        var presenter = TopLevel.GetTopLevel(box)!.GetVisualDescendants().OfType<MenuFlyoutPresenter>().LastOrDefault(presenter => presenter.IsEffectivelyVisible);
        return presenter == null ? [] : [.. presenter.GetVisualDescendants().OfType<Control>().Where(item => item is MenuItem or Separator).Select(item => (item as MenuItem)?.Header as string ?? "-")];
    }

    /// <summary>
    /// Clicks the item of the opened menu.
    /// </summary>
    public static Task ClickMenuAsync(this AppHost host, TopLevel window, string header)
    {
        var item = window.GetMenuItem(header) ?? throw new InvalidOperationException($"There is no \"{header}\" in the menu");
        return host.ClickAsync(window, item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value);
    }
}
