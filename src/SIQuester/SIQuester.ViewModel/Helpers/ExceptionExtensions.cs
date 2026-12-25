using SIQuester.ViewModel.Properties;
using System.ClientModel;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using YamlDotNet.Core;

namespace SIQuester.ViewModel.Helpers;

/// <summary>
/// Describes errors in the language of the interface: messages of .NET itself are always in English.
/// </summary>
public static partial class ExceptionExtensions
{
    private static readonly int[] DiskFullErrors = OperatingSystem.IsWindows() ? [unchecked((int)0x80070070), unchecked((int)0x80070027)] : [28, 69]; // ENOSPC, EDQUOT

    private static readonly int[] FileInUseErrors = OperatingSystem.IsWindows() ? [unchecked((int)0x80070020), unchecked((int)0x80070021)] : [11, 16, 35]; // EAGAIN, EBUSY

    private static readonly int ReadOnlyDiskError = OperatingSystem.IsWindows() ? unchecked((int)0x80070013) : 30; // EROFS

    /// <summary>
    /// A flash drive has been taken out, a network folder does not answer, a disk is damaged.
    /// </summary>
    private static readonly int[] DiskErrors = OperatingSystem.IsWindows()
        ? [.. new[] { 0x15, 0x17, 0x35, 0x40, 0x79, 0x45D }.Select(code => unchecked((int)0x80070000) | code)]
        : [5, 6, 19, 50, 51, 54, 57, 60, 64, 65, 70]; // EIO, ENXIO, ENODEV, ENETDOWN, ENETUNREACH, ECONNRESET, ENOTCONN, ETIMEDOUT, EHOSTDOWN, EHOSTUNREACH, ESTALE

    /// <summary>
    /// Flash drives with file systems of Windows do not allow some characters which are usual on a Mac.
    /// </summary>
    private static readonly int[] FileNameErrors = OperatingSystem.IsWindows() ? [unchecked((int)0x8007007B)] : [22, 92]; // EINVAL, EILSEQ

    /// <summary>
    /// Gets an error message for the user.
    /// </summary>
    public static string GetDescription(this Exception exception) => exception switch
    {
        AggregateException { InnerExceptions: [var inner] } => inner.GetDescription(),
        ClientResultException { InnerException: { } inner } => inner.GetDescription(), // Text generation service
        ClientResultException { Status: 401 or 403 } => Resources.ErrorApiKey,
        ClientResultException { Status: 429 } => Resources.ErrorApiLimit,
        ClientResultException { Status: > 0 and var status } => string.Format(Resources.ErrorServer, status),
        FileNotFoundException or DirectoryNotFoundException when !IsSystemMessage(exception) => exception.Message,
        FileNotFoundException => string.Format(Resources.ErrorFileNotFound, GetPath(exception)),
        DirectoryNotFoundException => string.Format(Resources.ErrorFolderNotFound, GetPath(exception)),
        UnauthorizedAccessException when IsSystemMessage(exception) => string.Format(Resources.ErrorAccessDenied, GetPath(exception)),
        PathTooLongException => Resources.ErrorPathTooLong,
        IOException when DiskFullErrors.Contains(exception.HResult) => Resources.ErrorDiskFull,
        IOException when FileInUseErrors.Contains(exception.HResult) => string.Format(Resources.ErrorFileInUse, GetPath(exception)),
        IOException when exception.HResult == ReadOnlyDiskError => Resources.ErrorReadOnlyDisk,
        IOException when DiskErrors.Contains(exception.HResult) => Resources.ErrorDisk,
        IOException when FileNameErrors.Contains(exception.HResult) && GetPath(exception) is { Length: > 0 } path => string.Format(Resources.ErrorFileName, Path.GetFileName(path)),
        InvalidDataException when IsArchiveMessage(exception) => Resources.ErrorDamagedArchive,
        EndOfStreamException => Resources.ErrorDamagedArchive,
        UriFormatException => Resources.ErrorWrongLink,
        XmlException { LineNumber: > 0 } error => string.Format(Resources.ErrorXml, error.LineNumber, error.LinePosition),
        XmlException => Resources.ErrorDamagedArchive, // The file is empty
        YamlException error => string.Format(Resources.ErrorXml, error.Start.Line, error.Start.Column),
        HttpRequestException { StatusCode: null } or HttpIOException => Resources.ErrorNoConnection,
        HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone } => Resources.ErrorLinkNotFound,
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized } => Resources.ErrorLinkForbidden,
        HttpRequestException { StatusCode: { } status } => string.Format(Resources.ErrorServer, (int)status),
        OperationCanceledException or TimeoutException => Resources.ErrorTimeout, // Operations cancelled by the user do not report errors
        _ => exception.Message
    };

    /// <summary>
    /// Own exceptions of the editor already have localized messages.
    /// </summary>
    private static bool IsSystemMessage(Exception exception) =>
        exception.Message.StartsWith("Could not find ", StringComparison.Ordinal) || exception.Message.StartsWith("Access to the path", StringComparison.Ordinal);

    private static bool IsArchiveMessage(Exception exception) => ArchiveMessageRegex().IsMatch(exception.Message);

    /// <summary>
    /// Gets the path that .NET puts in quotes.
    /// </summary>
    private static string GetPath(Exception exception) => PathRegex().Match(exception.Message) is { Success: true } match ? match.Groups[1].Value : "";

    [GeneratedRegex("'(.+)'", RegexOptions.Singleline)]
    private static partial Regex PathRegex();

    [GeneratedRegex("archive|central directory|local file header|unsupported compression method|block length|deflate|corrupt|while decoding|does not contain content", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ArchiveMessageRegex();
}
