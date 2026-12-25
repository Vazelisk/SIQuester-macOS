using System.Text;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Media file which can be added to a package.
/// </summary>
internal sealed class MediaFile
{
    /// <summary>
    /// Full path to the file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// File name in the composed Unicode form: macOS can return "й" as two characters.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// File name without extension.
    /// </summary>
    public string Title => System.IO.Path.GetFileNameWithoutExtension(Name);

    /// <summary>
    /// Names of folders between the source folder and the file.
    /// </summary>
    public IReadOnlyList<string> Folders { get; }

    /// <summary>
    /// Content type: image, audio, video or html.
    /// </summary>
    public string ContentType { get; }

    /// <summary>
    /// File size in bytes.
    /// </summary>
    public long Length { get; }

    /// <summary>
    /// The file has been unpacked from a package. Its name must not be changed.
    /// </summary>
    public bool IsPackageFile { get; }

    /// <param name="path">Full path to the file.</param>
    /// <param name="contentType">Content type.</param>
    /// <param name="length">File size.</param>
    /// <param name="folders">Names of folders between the source folder and the file.</param>
    /// <param name="name">Original name of the file if it differs from the name in the path (files unpacked from a package).</param>
    public MediaFile(string path, string contentType, long length, IReadOnlyList<string>? folders = null, string? name = null)
    {
        Path = path;
        Name = name ?? System.IO.Path.GetFileName(path).Normalize(NormalizationForm.FormC);
        IsPackageFile = name != null;
        ContentType = contentType;
        Length = length;
        Folders = folders ?? [];
    }

    public override string ToString() => string.Join('/', Folders.Append(Name));
}
