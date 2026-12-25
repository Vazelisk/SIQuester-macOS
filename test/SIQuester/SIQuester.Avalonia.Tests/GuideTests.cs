using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using System.Net;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The guide opened from the "Help" menu must describe the real menu: names of commands and shortcuts are compared with it.
/// </summary>
internal sealed partial class GuideTests
{
    /// <summary>
    /// Shortcuts of controls: they are absent in the menu.
    /// </summary>
    private static readonly string[] ControlShortcuts = ["⌘↩", "⇧⌘↩", "⌘+", "⌘−", "⌥⌘←", "⌥⌘→"];

    /// <summary>
    /// Everybody knows these shortcuts: they are the same in all Mac applications.
    /// </summary>
    private static readonly string[] SystemShortcuts = ["⌘H", "⌥⌘H", "⌘Q", "⌘M", "⌘A", "⇧⌘G", "Control⇧Tab"];

    private static readonly Dictionary<Key, string> KeyNames = new()
    {
        [Key.OemComma] = ",", [Key.Back] = "⌫", [Key.D1] = "1", [Key.D2] = "2",
    };

    [AvaloniaTest]
    public async Task Guide_DescribesRealMenu([Values("ru-RU", "en-US")] string language)
    {
        using var host = await AppHost.StartAsync(language: language);
        var guide = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Help", language[..2] + ".html"));
        NativeMenuItem[] menus = [.. NativeMenu.GetMenu(host.Window)!.Items.OfType<NativeMenuItem>()];

        // "Файл → Экспорт → <b>YAML</b>"
        var paths = PathRegex().Matches(guide).Select(match => WebUtility.HtmlDecode(TagRegex().Replace(match.Value, ""))).ToArray();
        Assert.That(paths, Has.Length.GreaterThan(4));
        var described = RowRegex().Matches(guide).SelectMany(row => row.Groups["keys"].Value.Split("&nbsp;")).SelectMany(ReadShortcuts).ToHashSet();
        var actual = menus.Append(new NativeMenuItem { Menu = NativeMenu.GetMenu(Application.Current!) }).SelectMany(GetItems).Select(item => item.Gesture).OfType<KeyGesture>().Select(Format).ToHashSet();

        Assert.Multiple(() =>
        {
            Assert.That(paths.Where(path => !Exists(menus, path.Split(" → "))), Is.Empty, "There are no such commands in the menu");
            Assert.That(described.Where(shortcut => shortcut.Contains('⌘')).Except(actual).Except(ControlShortcuts), Is.Empty, "Shortcuts which do not work");
            Assert.That(actual.Except(described).Except(SystemShortcuts), Is.Empty, "Shortcuts which are not described");
        });
    }

    private static bool Exists(IEnumerable<NativeMenuItem> items, ReadOnlySpan<string> path)
    {
        var name = path[0];
        var item = items.FirstOrDefault(item => item.Header?.TrimEnd('…') == name);
        return item != null && (path.Length == 1 || item.Menu != null && Exists(item.Menu.Items.OfType<NativeMenuItem>(), path[1..]));
    }

    private static IEnumerable<NativeMenuItem> GetItems(NativeMenuItem item) =>
        item.Menu == null ? [item] : item.Menu.Items.OfType<NativeMenuItem>().SelectMany(GetItems);

    /// <summary>
    /// Several keys after the modifiers are different shortcuts: "⌘ X C V".
    /// </summary>
    private static IEnumerable<string> ReadShortcuts(string html)
    {
        var keys = KeyRegex().Matches(html).Select(match => match.Groups[1].Value).ToArray();
        var modifiers = string.Concat(keys.TakeWhile(key => key is "⌘" or "⇧" or "⌥" or "Control"));
        return keys.SkipWhile(key => key is "⌘" or "⇧" or "⌥" or "Control").Select(key => modifiers + key);
    }

    private static string Format(KeyGesture gesture)
    {
        var command = gesture.KeyModifiers.HasFlag(PlatformKeys.CommandModifier) && gesture.Key != Key.Tab;

        return (command ? "" : gesture.KeyModifiers.HasFlag(KeyModifiers.Control) ? "Control" : "")
            + (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "⌥" : "")
            + (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "⇧" : "")
            + (command ? "⌘" : "")
            + KeyNames.GetValueOrDefault(gesture.Key, gesture.Key.ToString());
    }

    [GeneratedRegex(@"\b(Файл|Пакет|Инструменты|Справка|File|Package|Tools|Help) → ([^<→.]+ → )?(<b>[^<]+</b>|[^<.]+)")]
    private static partial Regex PathRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex("<tr><td>(?<keys>.+?)</td>")]
    private static partial Regex RowRegex();

    [GeneratedRegex("<kbd>(.+?)</kbd>")]
    private static partial Regex KeyRegex();
}
