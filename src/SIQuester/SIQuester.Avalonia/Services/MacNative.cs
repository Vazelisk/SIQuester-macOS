using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SIQuester.Mac.Services;

/// <summary>
/// Provides a few system functions which are not available in Avalonia.
/// </summary>
internal static partial class MacNative
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetClass(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetSelector(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendMessage(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendMessage(IntPtr receiver, IntPtr selector, IntPtr argument);

    /// <summary>
    /// Sends an action of the standard application menu, for example "hideOtherApplications:".
    /// </summary>
    public static void SendToApplication(string action)
    {
        if (OperatingSystem.IsMacOS())
        {
            SendToApplicationCore(action);
        }
    }

    [SupportedOSPlatform("macos")]
    private static void SendToApplicationCore(string action)
    {
        try
        {
            var application = SendMessage(GetClass("NSApplication"), GetSelector("sharedApplication"));

            if (application != IntPtr.Zero)
            {
                SendMessage(application, GetSelector(action), IntPtr.Zero);
            }
        }
        catch (Exception exc) when (exc is DllNotFoundException or EntryPointNotFoundException)
        {
            FileLog.Write("Warning", nameof(MacNative), exc.Message);
        }
    }
}
