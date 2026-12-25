using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Controls shared by all editors.
/// </summary>
internal sealed class SharedControlsTests
{
    private static Window Show(Control content)
    {
        var window = new Window { Content = content, Width = 600, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Press(TopLevel window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTest]
    public void NumberBox_WritesOnlyChangedValue()
    {
        var box = new NumberBox { Value = 5, Maximum = 120 };
        var writes = 0;
        box.PropertyChanged += (_, e) => writes += e.Property == NumberBox.ValueProperty ? 1 : 0;
        var window = Show(new StackPanel { Children = { box, new Button() } });

        box.Focus();
        ((StackPanel)window.Content!).Children[1].Focus();
        Assert.That(writes, Is.Zero, "Visiting the field must not change the package");

        box.Focus();
        box.SelectAll();
        window.KeyTextInput("7x");
        window.KeyTextInput("777");
        Assert.That(box.Value, Is.EqualTo(5), "The value is written on commit");
        Press(window, Key.Enter);
        Assert.That(box.Value, Is.EqualTo(120));

        box.SelectAll();
        window.KeyTextInput("-3");
        Press(window, Key.Escape);
        Assert.That(box.Text, Is.EqualTo("120"));
        window.Close();
    }

    [AvaloniaTest]
    public void OptionPicker_KeepsUnknownValue()
    {
        var picker = new OptionPicker { Value = "custom" };
        var window = Show(picker);
        picker.Options = new Dictionary<string, string> { ["simple"] = "С кнопкой", ["stake"] = "Со ставкой" };
        Dispatcher.UIThread.RunJobs();

        Assert.That(picker.Value, Is.EqualTo("custom"));
        Assert.That(picker.SelectedItem!.ToString(), Is.EqualTo("custom"));

        picker.SelectedIndex = 1;
        Assert.That(picker.Value, Is.EqualTo("stake"));

        picker.Options = null;
        Assert.That(picker.Value, Is.EqualTo("stake"));
        window.Close();
    }

    [AvaloniaTest]
    public async Task TextListEditor_EditsAnswers()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var answers = host.Document.Package.Rounds[0].Themes[0].Questions[0].Right;
        var editor = new TextListEditor { Items = answers };
        var window = Show(new StackPanel { Children = { editor, new Button() } });
        var box = editor.FindDescendant<TextBox>()!;

        box.Focus();
        box.SelectAll();
        window.KeyTextInput("Москва");
        Assert.That(answers, Is.EqualTo(new[] { "R1T1Q1" }), "Typing must not create an undo step for every letter");

        Press(window, Key.Enter);
        Assert.That(answers, Is.EqualTo(new[] { "Москва", "" }));
        Assert.That(answers.CurrentPosition, Is.EqualTo(1));

        window.KeyTextInput("Moscow");
        ((StackPanel)window.Content!).Children[1].Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.That(answers, Is.EqualTo(new[] { "Москва", "Moscow" }));

        host.Document.OperationsManager.Undo.Execute(null);
        host.Document.OperationsManager.Undo.Execute(null);
        host.Document.OperationsManager.Undo.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.That(answers, Is.EqualTo(new[] { "R1T1Q1" }));
        Assert.That(editor.FindDescendant<TextBox>()!.Text, Is.EqualTo("R1T1Q1"), "The editor must follow undo");
        window.Close();
    }

    [AvaloniaTest]
    public void ItemDrag_DropsItem_AndCanBeCancelled()
    {
        var source = new Border { Background = Brushes.Gray, Width = 100, Height = 40 };
        var target = new Border { Background = Brushes.Green, Width = 100, Height = 40 };
        object? dropped = null;
        source.PointerPressed += (_, e) => ItemDrag.Prepare(source, "item", "Элемент", e);
        ItemDrag.SetTarget(target, (item, point, _) => new DropPlace(new Avalonia.Rect(0, point.Y, 100, 2), () => dropped = item));

        var window = Show(new StackPanel { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Children = { source, target } });

        window.MouseDown(new Avalonia.Point(50, 20), MouseButton.Left);
        window.MouseMove(new Avalonia.Point(51, 21));
        Assert.That(ItemDrag.IsActive, Is.False, "Small movements are not dragging");
        window.MouseMove(new Avalonia.Point(50, 60));
        Assert.That(ItemDrag.IsActive, Is.True);
        window.MouseUp(new Avalonia.Point(50, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.That(dropped, Is.EqualTo("item"));
        Assert.That(ItemDrag.IsActive, Is.False);

        dropped = null;
        window.MouseDown(new Avalonia.Point(50, 20), MouseButton.Left);
        window.MouseMove(new Avalonia.Point(50, 60));
        Press(window, Key.Escape);
        window.MouseUp(new Avalonia.Point(50, 60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.That(dropped, Is.Null);
        window.Close();
    }
}
