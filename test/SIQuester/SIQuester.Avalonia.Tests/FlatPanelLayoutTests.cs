using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Arrangement and keyboard accessibility of all question editors in narrow panels of the tiles view.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatPanelLayoutTests
{
    private const int ScrollBarWidth = 16;

    private static Rect GetArea(Visual control, Visual root) => new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    /// <summary>
    /// Passes questions of the demo package: its themes contain all types of questions, content and answers.
    /// </summary>
    [AvaloniaTest]
    public async Task Editors_FitIntoPanel_AndAreReachable([Range(0, 3)] int theme, [Values] bool isFloating)
    {
        using var host = await StartWithPanelAsync(isFloating);

        foreach (var question in host.Package.Rounds[0].Themes[theme].Questions)
        {
            var name = $"{question.OwnerTheme!.Model.Name}, {question.Model.Price}";
            await host.SelectAsync(question);
            CheckPlaces(host.Panel, name);
            CheckKeyboard(host, name);
        }

        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False, "Visiting fields must not change anything");
        Assert.That(host.App.Messages, Is.Empty);
    }

    /// <summary>
    /// The frame of a selected text goes a bit beyond the edge of fields.
    /// </summary>
    [AvaloniaTest]
    public async Task FrameOfSelectedText_IsNotCut([Values] bool isFloating)
    {
        using var host = await StartWithPanelAsync(isFloating);
        await host.SelectAsync(host.Package.Rounds[0].Themes[0].Questions[0]);
        var item = host.Panel.FindDescendant<ContentItemView>()!;

        foreach (var parent in item.GetVisualAncestors().TakeWhile(parent => parent != host.Panel).Where(parent => parent.ClipToBounds))
        {
            var area = GetArea(item, parent);
            Assert.That((area.Left >= 0, area.Right <= parent.Bounds.Width), Is.EqualTo((true, true)), $"{parent} cuts the frame");
        }
    }

    /// <summary>
    /// Names and prices are typed with the font of the document, as in the tree.
    /// </summary>
    [AvaloniaTest]
    public async Task Fields_UseDocumentFont([Values(12, 24)] int size)
    {
        using var host = await StartWithPanelAsync(false);
        AppSettings.Default.FontSize = size;
        await host.SelectAsync(host.Package.Rounds[0].Themes[0].Questions[0]);
        Assert.That(MainField(host.Panel).FontSize, Is.EqualTo(size));
        host.Document.Navigate.Execute(host.Package);
        await host.LayoutAsync(300);
        Assert.That(host.Panel.GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible).Select(box => box.FontSize).Distinct(), Is.EqualTo(new double[] { size }));
    }

    /// <summary>
    /// Nothing is cut off and fields do not cover each other.
    /// </summary>
    private static void CheckPlaces(NodeEditPanel panel, string question)
    {
        var controls = panel.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible && control.Bounds.Width > 0 && control.FindAncestor<ScrollBar>() == null).ToArray();

        foreach (var control in controls.Where(control => control is TextBox or Button or ComboBox or CheckBox or MediaImage or TextBlock { Text.Length: > 0 }))
        {
            var area = GetArea(control, panel);
            Assert.That(area.Left, Is.GreaterThanOrEqualTo(-0.5), $"{question}: {control} is cut off");
            Assert.That(area.Right, Is.LessThanOrEqualTo(panel.Bounds.Width - ScrollBarWidth + 0.5), $"{question}: {control} is cut off");
        }

        var fields = controls.Where(control => control is TextBox or Button or ComboBox or CheckBox).Select(control => (control, area: GetArea(control, panel).Deflate(1))).ToArray();

        for (var i = 0; i < fields.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                Assert.That(fields[i].area.Intersects(fields[j].area), Is.False, $"{question}: {fields[i].control} covers {fields[j].control}");
            }
        }
    }

    /// <summary>
    /// The Tab key passes all fields, the focused field is always visible, Escape returns to tiles.
    /// </summary>
    private static void CheckKeyboard(FlatHost host, string question)
    {
        const int maximumFieldCount = 40;

        var panel = host.Panel;
        var viewport = panel.FindDescendant<ScrollViewer>()!;
        var boxes = panel.GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible).ToHashSet();

        for (var i = 0; i < maximumFieldCount && boxes.Count > 0; i++)
        {
            Press(host, Key.Tab);

            if (host.FocusedElement is not Control focused || !panel.IsKeyboardFocusWithin)
            {
                continue;
            }

            boxes.Remove((focused as TextBox)!);

            // The beginning of the field is visible even when the field is higher than the panel
            var area = GetArea(focused, viewport);
            Assert.That(area.Top, Is.GreaterThanOrEqualTo(-1).And.LessThan(viewport.Bounds.Height - 10), $"{question}: {focused} is outside of the panel");
        }

        Assert.That(boxes, Is.Empty, $"{question}: some fields cannot be reached");

        // The first press can finish editing of a duration or clear the selection of pictures
        for (var i = 0; i < 3 && !host.AreTilesFocused; i++)
        {
            Press(host, Key.Escape);
        }

        Assert.That(host.AreTilesFocused, $"{question}: Escape must return to tiles");
    }

    /// <summary>
    /// Presses the key without waiting: hundreds of fields are passed.
    /// </summary>
    private static void Press(FlatHost host, Key key)
    {
        host.Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }
}
