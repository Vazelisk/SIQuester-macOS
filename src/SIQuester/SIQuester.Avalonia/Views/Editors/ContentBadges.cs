using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Signs of a content item: number of a frame, playing together with the next item, duration, oral text, external link, problems.
/// </summary>
/// <remarks>
/// Most items have one or two signs, so controls are created when they are needed for the first time.
/// </remarks>
internal sealed class ContentBadges : WrapPanel
{
    private TextBlock? _number;
    private DurationBadge? _duration;
    private Icon? _joinIcon;
    private Icon? _oralIcon;
    private Icon? _linkIcon;
    private Icon? _warningIcon;

    /// <summary>
    /// Raised when the user has entered another duration.
    /// </summary>
    public event Action<TimeSpan>? DurationEntered;

    /// <summary>
    /// Raised when editing of the duration is finished from the keyboard.
    /// </summary>
    public event Action? DurationCompleted;

    /// <summary>
    /// Duration editor. Null when the item has no duration.
    /// </summary>
    public DurationBadge? Duration => _duration is { Parent: not null } ? _duration : null;

    public ContentBadges()
    {
        ItemSpacing = 4;
        VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>
    /// Shows signs of the item.
    /// </summary>
    /// <param name="item">Content item.</param>
    /// <param name="number">Number of the frame. Zero if it is not shown.</param>
    /// <param name="showDuration">Show the duration even if it is selected by the game.</param>
    /// <param name="canHaveDuration">Items of answer options have no duration.</param>
    /// <param name="warning">Description of problems or null.</param>
    public void Update(ContentItem item, int number, bool showDuration, bool canHaveDuration, string? warning)
    {
        var badges = new List<Control>(6);

        if (number > 0)
        {
            _number ??= new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0) }
                .WithResource(TextBlock.ForegroundProperty, "SecondaryForegroundBrush");

            _number.Text = number.ToString();
            badges.Add(_number);
        }

        if (!item.WaitForFinish)
        {
            badges.Add(_joinIcon ??= EditorUi.CreateIcon("app_layer", 15, "AccentBrush").WithToolTip(Strings.JoinWithNext));
        }

        if (canHaveDuration && (item.Duration > TimeSpan.Zero || showDuration || _duration?.IsEditing == true))
        {
            var duration = GetDuration();
            duration.Value = item.Duration;
            badges.Add(duration);
        }

        if (item.Placement == ContentPlacements.Replic)
        {
            badges.Add(_oralIcon ??= EditorUi.CreateIcon("app_message", 14).WithToolTip(Loc.T("Устный текст: его произносит ведущий", "Oral text: it is said by the showman")));
        }

        if (!item.IsRef && ContentOperations.IsMedia(item.Type))
        {
            badges.Add(_linkIcon ??= EditorUi.CreateIcon(EditorUi.LinkIcon, 14, "AccentBrush"));
            _linkIcon.WithToolTip($"{Loc.T("Внешняя ссылка, для игры нужен интернет", "External link, internet connection is required")}: {item.Value}");
        }

        if (warning != null)
        {
            badges.Add(_warningIcon ??= EditorUi.CreateIcon("app_warning", 15, "WarningBrush"));
            _warningIcon.WithToolTip(warning);
        }

        if (!Children.SequenceEqual(badges))
        {
            EditorUi.SetChildren(this, badges);
        }

        IsVisible = badges.Count > 0;
    }

    private DurationBadge GetDuration()
    {
        if (_duration == null)
        {
            _duration = new DurationBadge();
            _duration.ValueChanged += value => DurationEntered?.Invoke(value);
            _duration.Completed += () => DurationCompleted?.Invoke();
        }

        return _duration;
    }

    /// <summary>
    /// Opens the text field of the duration. The badge must be updated after that.
    /// </summary>
    /// <param name="value">Current duration.</param>
    /// <param name="text">Initial text. By default the current value is selected.</param>
    public void EditDuration(TimeSpan value, string? text)
    {
        var duration = GetDuration();
        duration.Value = value;
        duration.BeginEdit(text);
    }

    /// <summary>
    /// Writes the duration being typed.
    /// </summary>
    public void Commit() => _duration?.Commit();
}
