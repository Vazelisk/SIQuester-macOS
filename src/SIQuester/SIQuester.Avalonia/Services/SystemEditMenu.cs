using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SIQuester.Mac.Services;

/// <summary>
/// Standard "Edit" menu for system panels: without it Cmd+A does not select files there, and Cmd+V does not paste a file name.
/// </summary>
/// <remarks>
/// AppKit sends these keys through the main menu. When a panel gets the keyboard, Avalonia leaves there only the menu with the application name
/// (showAppMenuOnly in AvnWindow.mm), and items of the "Edit" menu of the application do not use the standard actions.
/// The menu exists only while a panel is opened: Avalonia adds the menu of the application after all existing items,
/// so a forgotten one would take its place.
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed partial class SystemEditMenu : IDisposable
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(100);

    private readonly nint _application = Send(GetClass("NSApplication"), GetSelector("sharedApplication"));

    /// <summary>
    /// Item of the main menu (NSMenuItem).
    /// </summary>
    private readonly nint _item;

    private readonly DispatcherTimer _timer;

    #region Objective-C

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetClass(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetSelector(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint PushPool();

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void PopPool(nint pool);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Send(nint receiver, nint selector, string argument);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint title, nint action, nint keyEquivalent);

    /// <summary>
    /// Creates a string which lives until the end of the current memory pool.
    /// </summary>
    private static nint CreateString(string text) => Send(GetClass("NSString"), GetSelector("stringWithUTF8String:"), text);

    #endregion

    /// <summary>
    /// Shows the menu until the result is disposed. Returns null if it is impossible.
    /// </summary>
    public static IDisposable? TryShow()
    {
        try
        {
            return new SystemEditMenu();
        }
        catch (Exception exc) when (exc is DllNotFoundException or EntryPointNotFoundException)
        {
            FileLog.Write("Warning", nameof(SystemEditMenu), exc.Message); // The mouse can be used instead
            return null;
        }
    }

    private SystemEditMenu()
    {
        var pool = PushPool();

        try
        {
            var title = CreateString(Loc.T("Правка", "Edit"));
            var menu = Send(Send(GetClass("NSMenu"), GetSelector("alloc")), GetSelector("initWithTitle:"), title);

            // Items without a target act on the panel. A capital letter means Shift
            foreach (var (header, action, key) in new[]
            {
                (Loc.T("Отменить", "Undo"), "undo:", "z"),
                (Loc.T("Повторить", "Redo"), "redo:", "Z"),
                (Loc.T("Вырезать", "Cut"), "cut:", "x"),
                (Loc.T("Копировать", "Copy"), "copy:", "c"),
                (Loc.T("Вставить", "Paste"), "paste:", "v"),
                (Loc.T("Выделить все", "Select all"), "selectAll:", "a"),
            })
            {
                Send(menu, GetSelector("addItemWithTitle:action:keyEquivalent:"), CreateString(header), GetSelector(action), CreateString(key));
            }

            _item = Send(Send(GetClass("NSMenuItem"), GetSelector("alloc")), GetSelector("initWithTitle:action:keyEquivalent:"), title, 0, CreateString(""));
            Send(_item, GetSelector("setSubmenu:"), menu);
            Send(menu, GetSelector("release")); // Now it belongs to the item
        }
        finally
        {
            PopPool(pool);
        }

        _timer = new DispatcherTimer(CheckInterval, DispatcherPriority.Normal, (_, _) => Attach());
        _timer.Start();
    }

    /// <summary>
    /// Adds the menu as soon as the panel has got the keyboard and only the menu of the application is left.
    /// </summary>
    private void Attach()
    {
        var mainMenu = Send(_application, GetSelector("mainMenu"));
        var itemCount = Send(mainMenu, GetSelector("numberOfItems"));

        // When another window gets or loses the keyboard, Avalonia takes the menu of the application away and adds it to the end again.
        // The first menu is always shown under the name of the application
        if (itemCount > 1 && Send(_item, GetSelector("menu")) == mainMenu && Send(mainMenu, GetSelector("indexOfItem:"), _item) == 0)
        {
            Send(mainMenu, GetSelector("removeItem:"), _item);
            itemCount--;
        }

        if (itemCount == 1 && Send(_item, GetSelector("menu")) == 0)
        {
            Send(mainMenu, GetSelector("addItem:"), _item);
        }
    }

    public void Dispose()
    {
        _timer.Stop();

        if (Send(_item, GetSelector("menu")) is not 0 and var mainMenu)
        {
            Send(mainMenu, GetSelector("removeItem:"), _item);
        }

        Send(_item, GetSelector("release"));
    }
}
