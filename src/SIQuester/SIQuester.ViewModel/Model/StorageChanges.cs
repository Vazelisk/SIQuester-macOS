namespace SIQuester.ViewModel.Model;

/// <summary>
/// Provides storage pending changes.
/// </summary>
public readonly struct StorageChanges
{
    /// <summary>
    /// Added items.
    /// </summary>
    public AddedFile[] Added { get; init; }

    /// <summary>
    /// Removed items.
    /// </summary>
    public string[] Removed { get; init; }

    /// <summary>
    /// Renamed items.
    /// </summary>
    public RenamedFile[] Renamed { get; init; }
}

/// <summary>
/// Describes a file that has been added to a storage but has not been saved yet.
/// </summary>
/// <param name="Path">Source file path.</param>
/// <param name="Name">File name in the storage.</param>
public readonly record struct AddedFile(string Path, string Name);

/// <summary>
/// Describes a renamed storage file.
/// </summary>
/// <param name="OldName">Old file name.</param>
/// <param name="NewName">New file name.</param>
public readonly record struct RenamedFile(string OldName, string NewName);
