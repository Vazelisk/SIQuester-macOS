namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Reduction of pictures before they are added.
/// </summary>
internal sealed class PictureOptionsViewModel : WizardOptions
{
    private bool _isEnabled;
    private int _maxSize = 1280;
    private int _quality = 85;

    /// <summary>
    /// Are pictures reduced.
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetOption(ref _isEnabled, value);
    }

    /// <summary>
    /// Maximum width and height of pictures.
    /// </summary>
    public int MaxSize
    {
        get => _maxSize;
        set => Set(ref _maxSize, value);
    }

    /// <summary>
    /// JPEG quality.
    /// </summary>
    public int Quality
    {
        get => _quality;
        set => Set(ref _quality, value);
    }

    /// <summary>
    /// Creates options of reduction or null if pictures are added as is.
    /// </summary>
    public PictureReduction? CreateReduction() => IsEnabled ? new PictureReduction(MaxSize, Quality) : null;
}
