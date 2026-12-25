using Avalonia.Input;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Keys for the selected frame. They are the same in the list of films and in the view of one film.
/// </summary>
internal static class FrameKeys
{
    /// <summary>
    /// Processes the key.
    /// </summary>
    /// <returns>Has the key been processed.</returns>
    public static bool Process(FilmViewModel film, KeyEventArgs e)
    {
        if (film.SelectedFrame is not { } frame)
        {
            return false;
        }

        switch (e.Key, e.KeyModifiers)
        {
            // The key with the letter "к" of the Russian layout: "кадр"
            case (Key.R, KeyModifiers.None):
                _ = film.ReplaceAsync(frame);
                return true;

            case (Key.Back or Key.Delete, KeyModifiers.None):
                film.Remove(frame);
                return true;

            case (Key.Up or Key.Down, KeyModifiers.Alt):
                film.Move(frame, film.Frames.IndexOf(frame) + (e.Key == Key.Up ? -1 : 2));
                return true;

            case (Key.Escape, KeyModifiers.None):
                film.SelectedFrame = null;
                return true;

            default:
                return false;
        }
    }
}
