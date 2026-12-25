using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Media file which can be changed by the optimizer.
/// </summary>
public abstract class MediaRow : ToolViewModel, IToolRow
{
    internal MediaFile File { get; }

    object? IToolRow.Key => (File.Category, Name);

    /// <summary>
    /// Must the file be changed.
    /// </summary>
    public bool IsChecked { get; set => Set(ref field, value); }

    public string Name => File.Name;

    /// <summary>
    /// Path to the picture or null for other files.
    /// </summary>
    public string? PicturePath => File.ContentType == SIPackages.Core.ContentTypes.Image ? File.Path : null;

    public string SizeText { get; }

    private protected MediaRow(MediaFile file)
    {
        File = file;
        SizeText = file.Path == null ? "—" : FileSize.Format(file.Length);
    }
}

/// <summary>
/// Image and its reduced copy.
/// </summary>
public sealed class ImageRow : MediaRow
{
    /// <summary>
    /// Reason why the image cannot be changed at all.
    /// </summary>
    internal string? SkipReason { get; }

    /// <summary>
    /// Result of the optimization or null if the image has not been processed yet.
    /// </summary>
    internal ImageResult? Result { get; private set; }

    /// <summary>
    /// Can the image be replaced by a smaller one.
    /// </summary>
    public bool IsReduced { get; private set => Set(ref field, value); }

    /// <summary>
    /// Width and height.
    /// </summary>
    public string DimensionsText { get; private set => Set(ref field, value); } = "";

    public string NewDimensionsText { get; private set => Set(ref field, value); } = "";

    public string NewSizeText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Gain or the reason why the image is left as is.
    /// </summary>
    public string StatusText { get; private set => Set(ref field, value); }

    /// <summary>
    /// Number of bytes saved by the replacement.
    /// </summary>
    internal long Gain => IsReduced ? File.Length - Result!.NewLength : 0;

    internal ImageRow(MediaFile file, string? skipReason) : base(file)
    {
        SkipReason = skipReason ?? (file.Path == null ? Loc.T("файл повреждён", "the file is damaged") : null);
        StatusText = SkipReason ?? "";
    }

    /// <summary>
    /// Shows the result.
    /// </summary>
    /// <param name="result">Result or null when the image must be processed again.</param>
    /// <param name="forbiddenReason">Reason why the result cannot be used or null.</param>
    internal void SetResult(ImageResult? result, string? forbiddenReason = null)
    {
        Result = result;
        IsReduced = result?.Status == ImageResultStatus.Reduced && forbiddenReason == null;
        IsChecked = IsReduced;

        if (result == null)
        {
            DimensionsText = NewDimensionsText = NewSizeText = "";
            StatusText = SkipReason ?? "";
            return;
        }

        DimensionsText = result.Size.IsEmpty ? "" : $"{result.Size.Width} × {result.Size.Height}";
        NewDimensionsText = IsReduced && result.NewSize != result.Size ? $"{result.NewSize.Width} × {result.NewSize.Height}" : "";
        NewSizeText = IsReduced ? FileSize.Format(result.NewLength) : "";

        StatusText = forbiddenReason ?? result.Status switch
        {
            ImageResultStatus.Reduced => $"−{Math.Round(100.0 * (File.Length - result.NewLength) / File.Length)} %",
            ImageResultStatus.NotSmaller => Loc.T("уже сжато", "already small"),
            ImageResultStatus.Animation => Loc.T("анимация", "animation"),
            _ => Loc.T("формат не поддерживается", "the format is not supported")
        };
    }

    public override string ToString() => RowText.Join(Name, SizeText, DimensionsText, NewSizeText, StatusText, RowText.GetState(IsChecked));
}

/// <summary>
/// File which is not used or has the same content as another one.
/// </summary>
public sealed class ExtraFileRow : MediaRow
{
    /// <summary>
    /// File which will be used instead of this one. Null for an unused file.
    /// </summary>
    internal MediaFile? Original { get; }

    /// <summary>
    /// Reason why the file cannot be removed or null.
    /// </summary>
    internal string? SkipReason { get; }

    public bool CanRemove => SkipReason == null;

    /// <summary>
    /// Kind of the file.
    /// </summary>
    public string TypeText => OptionLists.GetName(OptionLists.MediaTypes, File.ContentType);

    /// <summary>
    /// Explains what happens to the file.
    /// </summary>
    public string DetailsText => SkipReason ?? (Original == null
        ? ""
        : Loc.T($"вместо него — {Original.Name}", $"{Original.Name} is used instead"));

    internal ExtraFileRow(MediaFile file, MediaFile? original, string? skipReason) : base(file)
    {
        Original = original;
        SkipReason = skipReason;

        // Copies are not needed for sure, while an unused file could be kept for a new question
        IsChecked = original != null && skipReason == null;
    }

    public override string ToString() => RowText.Join(Name, TypeText, SizeText, DetailsText, RowText.GetState(IsChecked));
}
