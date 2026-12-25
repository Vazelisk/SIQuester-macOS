using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using NUnit.Framework;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Checks layout of pages.
/// </summary>
internal static class PageLayout
{
    /// <summary>
    /// Checks that texts and fields are not cut off by the edges of the page and that texts have enough space.
    /// </summary>
    public static void AssertNothingIsCut(Control page)
    {
        var problems = new List<string>();

        foreach (var control in page.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
        {
            if (control is not (TextBlock or TextBox or Button or ComboBox or CheckBox) || control.Bounds.Width <= 0)
            {
                continue;
            }

            if (control.FindAncestorOfType<TextBox>() != null || control.FindAncestorOfType<ScrollBar>() != null)
            {
                continue; // Parts of standard controls
            }

            var position = control.TranslatePoint(default, page) ?? default;

            if (position.X < -0.5 || position.X + control.Bounds.Width > page.Bounds.Width + 0.5)
            {
                problems.Add($"{Describe(control)} is outside of the page: {position.X}..{position.X + control.Bounds.Width} of {page.Bounds.Width}");
            }

            // A text without wrapping and trimming needs its full width
            if (control is TextBlock { TextWrapping: Avalonia.Media.TextWrapping.NoWrap } text
                && text.TextTrimming == Avalonia.Media.TextTrimming.None
                && text.FindAncestorOfType<ScrollContentPresenter>() is not { CanHorizontallyScroll: true }
                && text.TextLayout.WidthIncludingTrailingWhitespace > text.Bounds.Width + 1)
            {
                problems.Add($"{Describe(control)} needs {text.TextLayout.WidthIncludingTrailingWhitespace} but has {text.Bounds.Width}");
            }
        }

        Assert.That(problems, Is.Empty);
    }

    private static string Describe(Control control) => control switch
    {
        TextBlock text => $"Text \"{text.Text ?? text.Inlines?.Text}\"",
        ContentControl content => $"{control.GetType().Name} {control.Name} \"{content.Content}\"",
        _ => $"{control.GetType().Name} {control.Name}"
    };
}
