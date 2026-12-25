using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SIQuester.ViewModel.Helpers;

/// <summary>
/// Keeps properties of a file which is going to be replaced with its new version.
/// </summary>
/// <remarks>
/// A new file has neither access rights of the old one nor its Finder tags, comments and creation date. Mac applications keep them.
/// </remarks>
internal static class FileMetadata
{
    private const uint AccessControlList = 1; // COPYFILE_ACL
    private const uint ExtendedAttributes = 4; // COPYFILE_XATTR: tags and comments of Finder

    /// <summary>
    /// Copies everything except the content and the modification time. Errors are ignored: not all disks support these properties.
    /// </summary>
    public static void Copy(string source, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(target, File.GetUnixFileMode(source));

            if (OperatingSystem.IsMacOS())
            {
                // Separately: if the system refuses to copy one of the attributes, it skips everything that is left
                CopyFile(source, target, 0, AccessControlList);
                CopyFile(source, target, 0, ExtendedAttributes);
                CopyCreationTime(source, target);
            }
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    [SupportedOSPlatform("macos")]
    private static void CopyCreationTime(string source, string target)
    {
        var writeTime = File.GetLastWriteTimeUtc(target);
        File.SetCreationTimeUtc(target, File.GetCreationTimeUtc(source));

        // .NET changes the modification time instead if the disk does not store the creation one
        if (File.GetLastWriteTimeUtc(target) != writeTime)
        {
            File.SetLastWriteTimeUtc(target, writeTime);
        }
    }

    [DllImport("libc", EntryPoint = "copyfile")]
    private static extern int CopyFile([MarshalAs(UnmanagedType.LPUTF8Str)] string source, [MarshalAs(UnmanagedType.LPUTF8Str)] string target, nint state, uint flags);
}
