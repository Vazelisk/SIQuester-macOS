using SIPackages;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Defines what is happening during a question step.
/// </summary>
internal enum PlayStepKind
{
    /// <summary>
    /// The game announces a special question type.
    /// </summary>
    Announcement,

    /// <summary>
    /// A part of the question is shown.
    /// </summary>
    Content,

    /// <summary>
    /// Players press the button or give answers.
    /// </summary>
    Answering,

    /// <summary>
    /// The right answer is shown.
    /// </summary>
    Answer
}

/// <summary>
/// Describes one step of the question: everything that the game shows at once.
/// </summary>
/// <param name="Kind">Step kind.</param>
/// <param name="Title">Step description for the user.</param>
/// <param name="Items">Content shown during the step.</param>
/// <param name="Duration">Step time. If <see cref="HasOpenMedia" /> is set, this is the time of all other content.</param>
/// <param name="HasOpenMedia">The step also lasts until the end of audio or video which has no explicit duration.</param>
/// <param name="Note">Text shown on the board when the question itself has nothing to show.</param>
/// <param name="Point">Right point ("x,y,ratio") which must be marked on the last image.</param>
internal sealed record PlayStep(
    PlayStepKind Kind,
    string Title,
    IReadOnlyList<ContentItem> Items,
    TimeSpan Duration,
    bool HasOpenMedia = false,
    string? Note = null,
    string? Point = null);
