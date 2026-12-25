namespace SIQuester.ViewModel.Model;

/// <summary>
/// Provides document collection changes.
/// </summary>
public readonly struct MediaChanges
{
    /// <summary>
    /// Images changes.
    /// </summary>
    public StorageChanges ImagesChanges { get; init; }

    /// <summary>
    /// Audio changes.
    /// </summary>
    public StorageChanges AudioChanges { get; init; }

    /// <summary>
    /// Video changes.
    /// </summary>
    public StorageChanges VideoChanges { get; init; }

    /// <summary>
    /// Html changes.
    /// </summary>
    public StorageChanges HtmlChanges { get; init; }

    /// <summary>
    /// Package quality control flag. It is stored outside of the package XML.
    /// </summary>
    public bool HasQualityControl { get; init; }

    /// <summary>
    /// Size of the package file to which the changes belong.
    /// </summary>
    public long? PackageLength { get; init; }

    /// <summary>
    /// Modification time of the package file to which the changes belong.
    /// </summary>
    public DateTime? PackageTime { get; init; }
}
