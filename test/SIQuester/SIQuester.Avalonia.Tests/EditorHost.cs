using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;
using SkiaSharp;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Shows editors on the page of the document, so commands and shortcuts of the main window work as in the application.
/// </summary>
/// <remarks>
/// Usual contents of the page are taken away. Otherwise two editors of the same question would compete for the focus.
/// </remarks>
internal sealed class EditorHost : IDisposable
{
    private readonly StackPanel _panel = new() { Spacing = 12, Margin = new Thickness(12) };

    public AppHost App { get; }

    public Window Window => App.Window;

    public QDocument Document { get; }

    /// <summary>
    /// Answers for file and text dialogs.
    /// </summary>
    public TestDialogs Dialogs { get; }

    /// <summary>
    /// First question of the package.
    /// </summary>
    public QuestionViewModel Question => GetQuestion(0);

    /// <summary>
    /// Content of the first question.
    /// </summary>
    public ContentItemsViewModel Body => GetBody(Question);

    public QuestionViewModel GetQuestion(int index) => Document.Package.Rounds[0].Themes[0].Questions[index];

    /// <summary>
    /// Gets a parameter of the question.
    /// </summary>
    public static StepParameterViewModel? GetParameter(QuestionViewModel question, string key) =>
        question.Parameters.FirstOrDefault(parameter => parameter.Key == key).Value;

    public static ContentItemsViewModel GetBody(QuestionViewModel question) =>
        GetParameter(question, QuestionParameterNames.Question)?.ContentValue ?? throw new InvalidOperationException("The question is empty");

    /// <summary>
    /// Values of content items: texts and file names.
    /// </summary>
    public static string[] GetValues(ContentItemsViewModel content) => [.. content.Select(item => item.Model.Value)];

    private EditorHost(AppHost app)
    {
        App = app;
        Document = app.Document;
        Dialogs = new TestDialogs(Mac.App.Current!.PlatformManager);

        var page = app.Window.FindDescendant<DocumentView>() ?? throw new InvalidOperationException("The document is not shown");
        page.Content = new ScrollViewer { Content = _panel };
    }

    /// <summary>
    /// Opens the package in the application.
    /// </summary>
    /// <remarks>
    /// The culture set by the application does not reach tests: it is reset when an asynchronous method returns.
    /// So test classes must have the SetUICulture attribute.
    /// </remarks>
    public static async Task<EditorHost> StartAsync(string package, int width = 1100, int height = 700) =>
        new(await AppHost.StartAsync(package, width, height));

    /// <summary>
    /// Shows an editor of a question part. The editor is placed inside a node, as in the document view.
    /// </summary>
    public async Task<T> ShowAsync<T>(T editor, object dataContext, IItemViewModel? node = null) where T : Control
    {
        editor.DataContext = dataContext;
        var place = new Border { Child = editor, Background = Brushes.Transparent };
        EditScope.SetNode(place, node ?? Question);
        _panel.Children.Add(place);
        await LayoutAsync();
        return editor;
    }

    /// <summary>
    /// Shows all editors of the question like the tree does: parameters, answers at the right, information below.
    /// </summary>
    public async Task<(QuestionParametersView parameters, AnswersView answers, InfoView info)> ShowQuestionAsync(QuestionViewModel question)
    {
        var (parameters, answers, info) = (new QuestionParametersView { DataContext = question }, new AnswersView { DataContext = question, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, new InfoView { DataContext = question });

        Grid.SetColumn(answers, 1);
        Grid.SetRow(info, 1);

        var place = new Border
        {
            Background = Brushes.Transparent,
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                RowDefinitions = new RowDefinitions("Auto,Auto"),
                ColumnSpacing = 12,
                Children = { parameters, answers, info }
            }
        };

        EditScope.SetNode(place, question);
        _panel.Children.Add(place);
        await LayoutAsync();
        return (parameters, answers, info);
    }

    public void Remove(Control editor) => _panel.Children.Remove((Control)editor.Parent!);

    public void Clear() => _panel.Children.Clear();

    public Task LayoutAsync(int milliseconds = 60) => App.LayoutAsync(milliseconds);

    public Task WaitAsync(Func<bool> condition) => App.WaitAsync(condition);

    /// <summary>
    /// Gets an opened window: a dialog, a player.
    /// </summary>
    public T GetWindow<T>() where T : Window =>
        Window.OwnedWindows.OfType<T>().SingleOrDefault() ?? throw new InvalidOperationException($"{typeof(T).Name} is not opened");

    public bool HasWindow<T>() where T : Window => Window.OwnedWindows.OfType<T>().Any();

    private static TopLevel GetTopLevel(Visual control) => TopLevel.GetTopLevel(control) ?? throw new InvalidOperationException("The control is not shown");

    /// <summary>
    /// Centre of the control in the coordinates of its window.
    /// </summary>
    public static Point GetCenter(Visual control) => GetPoint(control, control.Bounds.Width / 2, control.Bounds.Height / 2);

    public static Point GetPoint(Visual control, double x, double y) =>
        control.TranslatePoint(new Point(x, y), GetTopLevel(control)) ?? throw new InvalidOperationException("The control is not shown");

    /// <summary>
    /// Clicks the centre of the control.
    /// </summary>
    public static void Click(Visual control, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left) =>
        Click(control, control.Bounds.Width / 2, control.Bounds.Height / 2, modifiers, button);

    /// <summary>
    /// Clicks a point of the control.
    /// </summary>
    public static void Click(Visual control, double x, double y, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left)
    {
        var (window, point) = (GetTopLevel(control), GetPoint(control, x, y));
        window.MouseMove(point, modifiers);
        window.MouseDown(point, button, modifiers);

        if (window.IsVisible)
        {
            window.MouseUp(point, button, modifiers); // The second click of a double one could close the window
        }

        Dispatcher.UIThread.RunJobs();
    }

    public static void DoubleClick(Visual control)
    {
        Click(control);
        Click(control);
    }

    /// <summary>
    /// Drags from one point to another.
    /// </summary>
    public void Drag(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None, TopLevel? window = null)
    {
        window ??= Window;
        window.MouseMove(from, modifiers);
        window.MouseDown(from, MouseButton.Left, modifiers);
        window.MouseMove(from + new Vector(6, 0), modifiers | RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, modifiers | RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None, TopLevel? window = null)
    {
        window ??= Window;
        window.KeyPress(key, modifiers, PhysicalKey.None, null);

        if (window.IsVisible)
        {
            window.KeyRelease(key, modifiers, PhysicalKey.None, null); // The key could close the window
        }

        Dispatcher.UIThread.RunJobs();
    }

    public void Type(string text, TopLevel? window = null)
    {
        (window ?? Window).KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    public void Undo()
    {
        App.Window.Undo();
        Dispatcher.UIThread.RunJobs();
    }

    public void Redo()
    {
        App.Window.Redo();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Text of the package as it will be saved.
    /// </summary>
    public string GetXml()
    {
        using var stream = new MemoryStream();
        Document.Document.SaveXml(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public Task ScreenshotAsync(string name, TopLevel? target = null) => App.ScreenshotAsync(name, target);

    /// <summary>
    /// Takes screenshots in light and dark themes.
    /// </summary>
    public async Task ScreenshotThemesAsync(string name, TopLevel? target = null)
    {
        await ScreenshotAsync(name, target);
        AppSettings.Default.Theme = ThemeOption.Dark;
        await LayoutAsync();
        await ScreenshotAsync(name + "-dark", target);
        AppSettings.Default.Theme = ThemeOption.Light;
        await LayoutAsync();
    }

    public void Dispose()
    {
        Dialogs.Dispose();
        App.Dispose();
    }

    /// <summary>
    /// Saves the package and opens it again.
    /// </summary>
    public async Task<SIDocument> SaveAndReloadAsync()
    {
        await Document.Save.ExecuteAsync(null);
        await LayoutAsync();
        return SIDocument.Load(new MemoryStream(File.ReadAllBytes(Document.Path)));
    }

    /// <summary>
    /// Selects a value of the drop-down list with the mouse.
    /// </summary>
    public async Task SelectAsync(OptionPicker picker, string title)
    {
        Click(picker);
        await LayoutAsync();

        var index = picker.Items.OfType<OptionItem>().TakeWhile(item => item.Title != title).Count();
        picker.ScrollIntoView(index);
        await LayoutAsync();

        Click(picker.ContainerFromIndex(index) ?? throw new InvalidOperationException($"There is no \"{title}\" in the list"));
        await LayoutAsync();
    }

    /// <summary>
    /// Clicks a menu item by its caption. Captions of nested items are separated by "/".
    /// </summary>
    public void ClickMenu(MenuFlyout menu, string path)
    {
        var items = menu.Items.OfType<MenuItem>();
        MenuItem? item = null;

        foreach (var header in path.Split('/'))
        {
            item = items.FirstOrDefault(menuItem => (string?)menuItem.Header == header)
                ?? throw new InvalidOperationException($"There is no \"{header}\" among: {string.Join(", ", items.Select(menuItem => menuItem.Header))}");

            items = item.Items.OfType<MenuItem>();
        }

        if (!item!.IsEnabled)
        {
            throw new InvalidOperationException($"\"{path}\" is disabled");
        }

        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Captions of menu items.
    /// </summary>
    public static string[] GetHeaders(MenuFlyout menu) => [.. menu.Items.OfType<MenuItem>().Select(item => (string)item.Header!)];

    #region Packages

    /// <summary>
    /// Creates a picture with a big number, so the order of frames is visible on screenshots.
    /// </summary>
    public static byte[] CreatePicture(int number, int width = 640, int height = 360)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColor.FromHsl(number * 53 % 360, 45, 45));

        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, height * 0.6f);
        canvas.DrawText(number.ToString(), width / 2f, height * 0.7f, SKTextAlign.Center, font, paint);
        canvas.Flush();

        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 85);
        return data.ToArray();
    }

    /// <summary>
    /// Creates picture files in a new folder.
    /// </summary>
    public static string[] CreatePictures(params string[] names)
    {
        var folder = TestEnvironment.CreateFolder();

        return [.. names.Select((name, index) =>
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, CreatePicture(index + 1));
            return path;
        })];
    }

    /// <summary>
    /// Creates a package like the one of a typical user: every question is a sequence of pictures, 5 seconds each.
    /// </summary>
    /// <param name="questions">Number of questions.</param>
    /// <param name="frames">Number of pictures in every question.</param>
    /// <param name="width">Width of pictures. Small pictures are created faster when many of them are necessary.</param>
    public static string CreateFrames(int questions = 2, int frames = 6, int width = 640)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "frames.siq");

        using var stream = File.Create(path);
        using var document = SIDocument.Create("Угадай фильм", "Автор", stream);
        var theme = new Theme { Name = "Тема 1" };

        for (var q = 1; q <= questions; q++)
        {
            var question = new Question { Price = 100 * q };
            var content = new List<ContentItem>();

            for (var f = 1; f <= frames; f++)
            {
                var name = $"film{q:00}_{f}.jpg";
                using var picture = new MemoryStream(CreatePicture((q - 1) * frames + f, width, width * 9 / 16));
                document.Images.AddFileAsync(name, picture).Wait();
                content.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name, Duration = TimeSpan.FromSeconds(5) });
            }

            question.Parameters[QuestionParameterNames.Question] = new StepParameter { Type = StepParameterTypes.Content, ContentValue = content };
            question.Right.Add($"Фильм {q}");
            question.Right.Add($"Film {q}");
            theme.Questions.Add(question);
        }

        var round = new Round { Name = "1-й раунд" };
        round.Themes.Add(theme);
        document.Package.Rounds.Add(round);
        document.Save();
        return path;
    }

    #endregion
}
