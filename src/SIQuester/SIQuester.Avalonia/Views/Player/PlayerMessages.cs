using SIPackages.Core;
using System.Text.Json;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Creates messages for the question board in addition to those sent by the player view model.
/// </summary>
/// <remarks>
/// Both the original web page and the simple board understand them. Names and properties are defined by the page.
/// </remarks>
internal static class PlayerMessages
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// Hides the "press the button" frame and pauses audio and video.
    /// </summary>
    public static string StopMedia { get; } = Serialize(new { Type = "endPressButtonByTimeout" });

    /// <summary>
    /// Continues paused audio and video.
    /// </summary>
    public static string ResumeMedia { get; } = Serialize(new { Type = "resumeMedia" });

    /// <summary>
    /// Shows the "press the button" frame.
    /// </summary>
    public static string PressButton { get; } = Serialize(new { Type = "beginPressButton" });

    /// <summary>
    /// Clears the board: content, sound, answer options and the right answer.
    /// </summary>
    public static string Clear { get; } = Serialize(new { Type = "questionEnd" });

    /// <summary>
    /// Loads the page again: another question has been published. Processed by the script which connects the page to the editor.
    /// </summary>
    public static string Reload { get; } = Serialize(new { Type = "reload" });

    /// <summary>
    /// Shows texts at once instead of colouring them gradually.
    /// </summary>
    public static string ShowTextAtOnce { get; } = Serialize(new { Type = "setReadingSpeed", ReadingSpeed = 0 });

    /// <summary>
    /// Changes the text at the top of the board.
    /// </summary>
    public static string Caption(string caption) => Serialize(new { Type = "tableCaption", Caption = caption });

    /// <summary>
    /// Changes the phrase of the showman.
    /// </summary>
    public static string Replic(string text) => Serialize(new { Type = "replic", PersonCode = "s", Text = text });

    /// <summary>
    /// Announces a special question type.
    /// </summary>
    public static string QuestionType(string typeName) =>
        Serialize(new { Type = "questionType", QuestionType = typeName, IsDefault = false, IsNoRisk = typeName == QuestionTypes.NoRisk });

    /// <summary>
    /// Shows the "right answer" caption and removes the question. The answer content must be sent afterwards.
    /// </summary>
    public static string RightAnswerStart(string answer) => Serialize(new { Type = "rightAnswerStart", Answer = answer });

    /// <summary>
    /// Shows content on the screen.
    /// </summary>
    public static string Screen(IEnumerable<(string Type, string Value)> content) =>
        Serialize(new { Type = "content", Placement = ContentPlacements.Screen, Content = content.Select(item => new { item.Type, item.Value }) });

    /// <summary>
    /// Plays audio in the background.
    /// </summary>
    public static string Background(string audio) =>
        Serialize(new { Type = "content", Placement = ContentPlacements.Background, Content = new[] { new { Type = ContentTypes.Audio, Value = audio } } });

    /// <summary>
    /// Sets the language of captions.
    /// </summary>
    public static string Language(string language) => Serialize(new { Type = "setLanguage", Language = language });

    private static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);
}
