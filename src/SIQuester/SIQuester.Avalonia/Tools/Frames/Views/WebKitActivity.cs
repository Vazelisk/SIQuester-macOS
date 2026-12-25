using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Asks WebKit to go on working when its view is not visible.
/// </summary>
/// <remarks>
/// By default, WebKit suspends a view whose window is covered or minimized. Frames of many films are taken for several minutes,
/// and the user looks for titles and posters in a browser meanwhile.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static partial class WebKitActivity
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";

    /// <summary>
    /// WKInactiveSchedulingPolicyNone.
    /// </summary>
    private const nint NoSuspension = 2;

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetSelector(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial byte SendWithAnswer(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint receiver, nint selector, nint argument);

    /// <summary>
    /// Forbids suspension of the view. Does nothing in versions of macOS where it is impossible.
    /// </summary>
    /// <param name="webView">WKWebView object.</param>
    public static void Keep(nint webView)
    {
        if (webView == 0)
        {
            return;
        }

        // The configuration is a copy, but the object with preferences belongs to the view
        var configuration = Send(webView, GetSelector("configuration"));
        var preferences = configuration == 0 ? 0 : Send(configuration, GetSelector("preferences"));
        var setter = GetSelector("setInactiveSchedulingPolicy:");

        // The property has appeared in macOS 14
        if (preferences != 0 && SendWithAnswer(preferences, GetSelector("respondsToSelector:"), setter) != 0)
        {
            Send(preferences, setter, NoSuspension);
        }
    }
}
