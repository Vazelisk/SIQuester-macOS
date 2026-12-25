using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Answer which is a point on a picture: calculations, small editor, window with the picture.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class PointEditorTests
{
    [TestCase("0.46,0.7,1.33", 0.46, 0.7, 1.33)]
    [TestCase("0,1,0.5", 0, 1, 0.5)]
    [TestCase("0.5,0.25", 0.5, 0.25, null)]
    [TestCase("1.5,-2,1", 1, 0, 1.0)]
    public void Answer_IsParsed(string text, double x, double y, double? aspect)
    {
        Assert.That(PointGeometry.TryParse(text, out var point, out var ratio), Is.True);
        Assert.That(point, Is.EqualTo(new Point(x, y)));
        Assert.That(ratio, Is.EqualTo(aspect));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("A")]
    [TestCase("0.5")]
    [TestCase("текст, другой")]
    [TestCase("NaN,1,1")]
    public void OtherAnswers_AreNotPoints(string? text) => Assert.That(PointGeometry.TryParse(text, out _, out _), Is.False);

    [Test]
    public void Answer_IsWritten_WithTwoDigits()
    {
        // The format must not depend on the language
        Assert.That(PointGeometry.Format(new Point(0.4567, 0.7), 1600.0 / 900), Is.EqualTo("0.46,0.7,1.78"));
        Assert.That(PointGeometry.Format(new Point(-1, 2), 1), Is.EqualTo("0,1,1"));
        Assert.That(PointGeometry.FormatNumber(0.46), Is.EqualTo("0,46"));
        Assert.That(PointGeometry.LimitDeviation(0.777), Is.EqualTo(0.5));
        Assert.That(PointGeometry.LimitDeviation(0.056), Is.EqualTo(0.06));
    }

    [Test]
    public void Picture_IsFitted_AndScaled()
    {
        var area = new Size(400, 400);
        var picture = new Size(1600, 800);

        var bounds = PointGeometry.GetPictureBounds(area, picture);
        Assert.That(bounds, Is.EqualTo(new Rect(0, 100, 400, 200)));
        Assert.That(PointGeometry.ToRelative(new Point(100, 150), bounds), Is.EqualTo(new Point(0.25, 0.25)));
        Assert.That(PointGeometry.ToRelative(new Point(-50, 390), bounds), Is.EqualTo(new Point(0, 1)), "A click outside of the picture selects its edge");
        Assert.That(PointGeometry.ToAbsolute(new Point(0.25, 0.25), bounds), Is.EqualTo(new Point(100, 150)));
        Assert.That(PointGeometry.GetRadius(0.1, bounds), Is.EqualTo(20), "The deviation is a part of the smaller side");

        // A bigger picture fills the area completely
        Assert.That(PointGeometry.LimitOffset(area, picture, 1, new Vector(50, 50)), Is.EqualTo(default(Vector)));
        Assert.That(PointGeometry.LimitOffset(area, picture, 4, new Vector(5000, -5000)), Is.EqualTo(new Vector(600, -200)));
        Assert.That(PointGeometry.GetPictureBounds(default, picture), Is.EqualTo(default(Rect)));
    }

    /// <summary>
    /// Opens the question of the demo package: "find the boat".
    /// </summary>
    private static async Task<(EditorHost host, QuestionViewModel question, AnswersView view, PointAnswerEditor editor)> StartAsync()
    {
        var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), 1000, 640);
        var question = host.Document.Package.Rounds[0].Themes.SelectMany(theme => theme.Questions).First(item => item.IsPointAnswer);
        var view = await host.ShowAsync(new AnswersView(), question, question);
        var editor = (PointAnswerEditor)view.Editor!;

        await host.WaitAsync(() => editor.Preview.Picture != null);
        return (host, question, view, editor);
    }

    private static string? GetDeviation(QuestionViewModel question) => EditorHost.GetParameter(question, QuestionParameterNames.AnswerDeviation)?.Model.SimpleValue;

    /// <summary>
    /// Opens the window by the button of the editor.
    /// </summary>
    private static async Task<PointWindow> OpenAsync(EditorHost host, PointAnswerEditor editor)
    {
        EditorHost.Click(editor.SelectButton);
        await host.WaitAsync(() => host.HasWindow<PointWindow>());
        var window = host.GetWindow<PointWindow>();
        await host.WaitAsync(() => window.Canvas.Picture != null && window.Canvas.IsFocused);
        return window;
    }

    [AvaloniaTest]
    public async Task Coordinates_AreTyped_WithUndo()
    {
        var (host, question, _, editor) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        Assert.That(question.Right[0], Is.EqualTo("0.46,0.7,1.33"));
        Assert.That((editor.XBox.Text, editor.YBox.Text, editor.DeviationBox.Text), Is.EqualTo(("0,46", "0,7", "0,05")));

        EditorHost.Click(editor.XBox);
        editor.XBox.SelectAll();
        host.Type("x");
        host.Type("0.25");
        Assert.That(question.Right[0], Is.EqualTo("0.46,0.7,1.33"), "The value is written when it is entered");
        host.Press(Key.Enter);
        Assert.That(question.Right[0], Is.EqualTo("0.25,0.7,1.33"));
        Assert.That(editor.Preview.Point, Is.EqualTo(new Point(0.25, 0.7)));

        EditorHost.Click(editor.DeviationBox);
        editor.DeviationBox.SelectAll();
        host.Type("7");
        EditorHost.Click(editor.YBox);
        Assert.That(GetDeviation(question), Is.EqualTo("0.5"), "The deviation is limited");

        host.Press(Key.Down);
        Assert.That(question.Right[0], Is.EqualTo("0.25,0.69,1.33"));

        host.Undo();
        host.Undo();
        Assert.That(editor.DeviationBox.Text, Is.EqualTo("0,05"));
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That((editor.XBox.Text, editor.YBox.Text), Is.EqualTo(("0,46", "0,7")));

        // Visiting of the fields changes nothing
        editor.XBox.Focus();
        editor.YBox.Focus();
        editor.DeviationBox.Focus();
        editor.XBox.Focus();
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Point_IsSelected_OnPicture_AsSingleStep()
    {
        var (host, question, _, editor) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        var window = await OpenAsync(host, editor);
        var canvas = window.Canvas;

        Assert.That(canvas.Point, Is.EqualTo(new Point(0.46, 0.7)));
        await host.ScreenshotAsync("editors-point", window);

        var target = PointGeometry.ToAbsolute(new Point(0.2, 0.3), canvas.PictureBounds);
        EditorHost.Click(canvas, target.X, target.Y);
        Assert.That(canvas.Point, Is.EqualTo(new Point(0.2, 0.3)));
        Assert.That((window.XBox.Text, window.YBox.Text), Is.EqualTo(("0,2", "0,3")));

        // The point can be moved from the keyboard
        host.Press(Key.Right, window: window);
        host.Press(Key.Down, RawInputModifiers.Shift, window);
        Assert.That(canvas.Point, Is.EqualTo(new Point(0.21, 0.35)));

        window.DeviationSlider.Value = 0.1;
        Assert.That(window.DeviationBox.Text, Is.EqualTo("0,1"));
        await host.ScreenshotThemesAsync("editors-point-moved", window);
        Assert.That(host.GetXml(), Is.EqualTo(before), "Nothing is changed until the window is accepted");

        host.Press(Key.Enter, window: window);
        await host.WaitAsync(() => !host.HasWindow<PointWindow>());
        await host.LayoutAsync();
        Assert.That(question.Right[0], Is.EqualTo("0.21,0.35,1.33"));
        Assert.That(GetDeviation(question), Is.EqualTo("0.1"));
        Assert.That(editor.XBox.Text, Is.EqualTo("0,21"));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before), "The point and the deviation are a single undo step");
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Picture_IsScaled_AndMoved()
    {
        var (host, _, _, editor) = await StartAsync();
        using var _ = host;
        var window = await OpenAsync(host, editor);
        var canvas = window.Canvas;

        // The place under the pointer stays there
        var position = EditorHost.GetPoint(canvas, 300, 200);
        var place = PointGeometry.ToRelative(new Point(300, 200), canvas.PictureBounds);
        window.MouseMove(position);
        window.MouseWheel(position, new Vector(0, 3));
        await host.LayoutAsync();
        Assert.That(canvas.Zoom, Is.EqualTo(1.728).Within(0.001));
        Assert.That(PointGeometry.ToRelative(new Point(300, 200), canvas.PictureBounds), Is.EqualTo(place));
        Assert.That(window.ScaleText, Is.EqualTo("173 %"));
        await host.ScreenshotAsync("editors-point-zoom", window);

        // The right button moves the picture and not the point
        var (point, left) = (canvas.Point, canvas.PictureBounds.Left);
        window.MouseDown(position, MouseButton.Right);
        window.MouseMove(position + new Vector(40, 0), RawInputModifiers.RightMouseButton);
        window.MouseUp(position + new Vector(40, 0), MouseButton.Right);
        Assert.That(canvas.PictureBounds.Left, Is.EqualTo(left + 40).Within(0.01));
        Assert.That(canvas.Point, Is.EqualTo(point));

        host.Press(Key.D0, window: window);
        Assert.That(canvas.Zoom, Is.EqualTo(1));
        host.Press(Key.OemPlus, window: window);
        Assert.That(canvas.Zoom, Is.EqualTo(1.2).Within(0.001));
        host.Press(Key.OemMinus, window: window);
        Assert.That(canvas.Zoom, Is.EqualTo(1).Within(0.001));

        foreach (var (name, zoom) in new[] { ("zoomIn", 1.2), ("zoomIn", 1.44), ("zoomOut", 1.2), ("zoomReset", 1) })
        {
            EditorHost.Click(window.FindDescendant<Button>(button => button.Name == name)!);
            Assert.That(canvas.Zoom, Is.EqualTo(zoom).Within(0.001), name);
        }

        // The window can be small
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        await host.ScreenshotAsync("editors-point-small", window);
        PageLayout.AssertNothingIsCut((Control)window.Content!);
    }

    [TestCase(Key.Escape, RawInputModifiers.None)]
    [TestCase(Key.W, RawInputModifiers.Control)]
    [AvaloniaTest]
    public async Task Window_IsCancelled(Key key, RawInputModifiers modifiers)
    {
        var (host, _, _, editor) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        var window = await OpenAsync(host, editor);
        EditorHost.Click(window.Canvas);
        host.Press(key, modifiers, window);
        await host.WaitAsync(() => !host.HasWindow<PointWindow>());
        Assert.That(host.GetXml(), Is.EqualTo(before));

        window = await OpenAsync(host, editor);
        EditorHost.Click(window.Canvas);
        EditorHost.Click(window.CancelButton);
        await host.WaitAsync(() => !host.HasWindow<PointWindow>());
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task NewPoint_IsSelected_WithoutPreviousAnswer()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(), 1000, 640);
        host.Question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Point);
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "" }));

        var view = await host.ShowAsync(new AnswersView(), host.Question);
        var editor = (PointAnswerEditor)view.Editor!;
        await host.WaitAsync(() => editor.Preview.Picture != null);
        Assert.That(editor.XBox.Text, Is.Empty);
        await host.ScreenshotAsync("editors-point-new");

        // The window can be opened by a click on the picture too
        EditorHost.Click(editor.Preview);
        await host.WaitAsync(() => host.HasWindow<PointWindow>());
        var window = host.GetWindow<PointWindow>();
        await host.WaitAsync(() => window.Canvas.Picture != null);
        Assert.That(window.AcceptButton.IsEnabled, Is.False, "There is nothing to accept yet");
        Assert.That(window.DeviationBox.Text, Is.EqualTo("0,05"), "It is almost impossible to click a place without any deviation");

        host.Press(Key.Right, window: window);
        Assert.That(window.Canvas.Point, Is.EqualTo(new Point(0.5, 0.5)), "The first key press puts the point to the centre");
        EditorHost.Click(window.AcceptButton);
        await host.WaitAsync(() => !host.HasWindow<PointWindow>());
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "0.5,0.5,1.78" }));
        Assert.That(GetDeviation(host.Question), Is.EqualTo("0.05"));
    }

    [AvaloniaTest]
    public async Task Picture_IsRequired_AsLastItem()
    {
        var (host, question, _, editor) = await StartAsync();
        using var _ = host;
        Assert.That(editor.SelectButton.IsEnabled, Is.True);
        Assert.That(editor.Preview.IsVisible, Is.True);

        EditorHost.GetBody(question).AddText.Execute(null);
        await host.LayoutAsync();
        Assert.That(editor.SelectButton.IsEnabled, Is.False);
        Assert.That(editor.Preview.IsVisible, Is.False);
        Assert.That(editor.Hint, Does.Contain("должно быть изображение"));
        await host.ScreenshotAsync("editors-point-no-picture");

        host.Undo();
        await host.LayoutAsync();
        Assert.That(editor.SelectButton.IsEnabled, Is.True);
        Assert.That(editor.Hint, Is.Null);
    }
}
