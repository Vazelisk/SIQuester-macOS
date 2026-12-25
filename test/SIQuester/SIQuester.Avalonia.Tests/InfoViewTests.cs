using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using Utils;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Authors, sources and comments.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class InfoViewTests
{
    [TearDown]
    public void TearDown() => MediaPlayback.ExternalOpener = Browser.Open;

    private static async Task<(EditorHost host, InfoView view)> StartAsync(bool showEmpty, Func<EditorHost, IItemViewModel>? getNode = null)
    {
        var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var node = getNode?.Invoke(host) ?? host.Question;
        return (host, await host.ShowAsync(new InfoView { ShowEmpty = showEmpty }, node, node));
    }

    /// <summary>
    /// Captions of shown rows.
    /// </summary>
    private static string[] GetCaptions(InfoView view) => [.. view.Rows.Select(row => row.FindDescendant<TextBlock>(text => text.Classes.Contains("label"))!.Text!)];

    private static LinksRow GetLinks(InfoView view, int index) => view.Rows.OfType<LinksRow>().ElementAt(index);

    private static TextBox[] GetBoxes(LinksRow row) => [.. row.Editor!.GetVisualDescendants().OfType<TextBox>()];

    [AvaloniaTest]
    public async Task OnlyExistingRows_AreShown_InTree()
    {
        var (host, view) = await StartAsync(false);
        using var _ = host;
        Assert.That(view.Rows, Is.Empty);

        // Commands of the toolbar create rows and start editing
        host.Question.AddAuthors.Execute(null);
        await host.LayoutAsync();
        Assert.That(GetBoxes(GetLinks(view, 0))[0].IsFocused, Is.True);
        Assert.That(host.Document.ActiveItem, Is.EqualTo(host.Question.Info.Authors));
        host.Type("Иван Петров");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        host.Type("Пётр Иванов");

        host.Question.AddSources.Execute(null);
        await host.LayoutAsync();
        host.Type("https://example.com/книга");
        host.Question.AddComments.Execute(null);
        await host.LayoutAsync();
        host.Type("Первая строка");
        host.Press(Key.Enter);
        host.Type("Вторая");
        host.Question.AddShowmanComments.Execute(null);
        await host.LayoutAsync();
        host.Type("Ударение на второй слог");
        host.App.Window.FlushEditing();

        var info = host.Question.Info;
        Assert.That(GetCaptions(view), Is.EqualTo(new[] { "Авторы:", "Источники:", "Комментарии:", "Комментарии ведущему:" }));
        Assert.That(info.Authors, Is.EqualTo(new[] { "Иван Петров", "Пётр Иванов" }));
        Assert.That(info.Sources, Is.EqualTo(new[] { "https://example.com/книга" }));
        Assert.That(info.Comments.Text.ReplaceLineEndings("\n"), Is.EqualTo("Первая строка\nВторая"));
        Assert.That(info.ShowmanComments.Text, Is.EqualTo("Ударение на второй слог"));
        await host.ScreenshotThemesAsync("editors-info");

        using (var document = await host.SaveAndReloadAsync())
        {
            var saved = document.Package.Rounds[0].Themes[0].Questions[0].Info;
            Assert.That(saved.Authors, Is.EqualTo(info.Authors));
            Assert.That(saved.Sources, Is.EqualTo(info.Sources));
            Assert.That(saved.Comments.Text.ReplaceLineEndings("\n"), Is.EqualTo("Первая строка\nВторая"));
            Assert.That(saved.ShowmanComments!.Text, Is.EqualTo("Ударение на второй слог"));
        }

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(GetCaptions(view), Is.EqualTo(new[] { "Комментарии ведущему:" }), "A field with the caret stays on its place");
        host.Window.FocusManager!.Focus(null);
        await host.LayoutAsync();
        Assert.That(view.Rows, Is.Empty);
    }

    [AvaloniaTest]
    public async Task EmptyComment_Disappears()
    {
        var (host, view) = await StartAsync(false);
        using var _ = host;
        var other = await host.ShowAsync(new Button { Content = "x" }, new object());

        // The user has changed his mind: the word which makes the row visible must not stay in the package
        host.Question.AddComments.Execute(null);
        await host.LayoutAsync();
        Assert.That(view.Rows.OfType<CommentRow>().Single().Box.Text, Is.Empty);
        other.Focus();
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Comments.Text, Is.Empty);
        Assert.That(view.Rows, Is.Empty);

        // The row stays while its text is being edited
        host.Question.Info.Comments.Text = "Комментарий к вопросу";
        await host.LayoutAsync();
        var box = view.Rows.OfType<CommentRow>().Single().Box;
        box.Focus();
        box.SelectAll();
        host.Press(Key.Back);
        await host.LayoutAsync();
        Assert.That(view.Rows, Has.Exactly(1).Items);
        other.Focus();
        await host.LayoutAsync();
        Assert.That(view.Rows, Is.Empty);

        host.Undo();
        await host.LayoutAsync();
        Assert.That(view.Rows.OfType<CommentRow>().Single().Box.Text, Is.EqualTo("Комментарий к вопросу"));

        // The button near the text does the same
        EditorHost.Click(view.Rows.Single());
        await host.LayoutAsync();
        EditorHost.Click(view.Rows.Single().Buttons!.Children[0]);
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Comments.Text, Is.Empty);
        Assert.That(view.Rows, Is.Empty);
    }

    [AvaloniaTest]
    public async Task AllRows_AreShown_InPanel()
    {
        var (host, view) = await StartAsync(true);
        using var _ = host;
        var before = host.GetXml();
        Assert.That(GetCaptions(view), Is.EqualTo(new[] { "Авторы", "Источники", "Комментарии", "Комментарии ведущему" }), "Other captions of the panel have no colons");
        Assert.That(GetLinks(view, 0).Editor, Is.Null);

        // The first author is typed to the empty field, the next ones are added by Enter
        EditorHost.Click(GetLinks(view, 0).EmptyBox!);
        host.Type("Автор 1");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(GetBoxes(GetLinks(view, 0))[0].IsFocused, Is.True, "The user continues typing at the same place");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        host.Type("Автор 2");
        host.App.Window.FlushEditing();
        Assert.That(host.Question.Info.Authors, Is.EqualTo(new[] { "Автор 1", "Автор 2" }));
        await host.ScreenshotThemesAsync("editors-info-form");

        // Backspace removes emptied items including the last one
        host.Press(Key.A, RawInputModifiers.Control);
        host.Press(Key.Back);
        host.Press(Key.Back);
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Authors, Is.EqualTo(new[] { "Автор 1" }));
        host.Press(Key.A, RawInputModifiers.Control);
        host.Press(Key.Back);
        host.Press(Key.Back);
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Authors, Is.Empty);
        Assert.That(GetLinks(view, 0).EmptyBox!.IsFocused, Is.True);

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Authors, Is.EqualTo(new[] { "Автор 1" }), "Clearing and removing are a single undo step");

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task FocusedField_HasSingleFrame_InPanel([Values] bool isComment)
    {
        var (host, view) = await StartAsync(true);
        using var _ = host;
        var box = isComment ? view.Rows.OfType<CommentRow>().First().Box : GetLinks(view, 0).EmptyBox!;
        var frame = box.FindAncestor<Border>()!;
        var size = box.Bounds.Size;
        EditorHost.Click(box);
        await host.LayoutAsync(300);

        Assert.That(((ISolidColorBrush)frame.BorderBrush!).Color, Is.EqualTo(frame.GetThemeColor("AccentBrush")));
        Assert.That(((ISolidColorBrush)box.FindDescendant<Border>(border => border.Name == "PART_BorderElement")!.BorderBrush!).Color.A, Is.Zero, "The field has its own frame inside the first one");
        Assert.That(box.Bounds.Size, Is.EqualTo(size), "The text must not move");

        if (isComment)
        {
            host.App.Window.FocusManager!.Focus(null);
        }
        else
        {
            // The list appears instead of the field. Each of its items has its own frame
            host.Type("Автор");
            host.Press(Key.Enter);
        }

        await host.LayoutAsync(300);
        Assert.That(GetLinks(view, 0).Editor, isComment ? Is.Null : Is.Not.Null);
        Assert.That(((ISolidColorBrush)frame.BorderBrush!).Color, Is.EqualTo(frame.GetThemeColor("InputBorderBrush")));
    }

    [AvaloniaTest]
    public async Task OtherNodes_HaveNoShowmanComments()
    {
        var (host, view) = await StartAsync(true, host => host.Document.Package.Rounds[0].Themes[0]);
        using var _ = host;
        Assert.That(GetCaptions(view), Is.EqualTo(new[] { "Авторы", "Источники", "Комментарии" }));

        // But a package can contain them anywhere
        host.Document.Package.Rounds[0].Info.ShowmanComments.Text = "Объявите раунд";
        view.DataContext = host.Document.Package.Rounds[0];
        await host.LayoutAsync();
        Assert.That(GetCaptions(view), Has.Length.EqualTo(4));

        // The package always has an author
        view.DataContext = host.Document.Package;
        await host.LayoutAsync();
        var box = GetBoxes(GetLinks(view, 0))[0];
        box.Focus();
        box.SelectAll();
        host.Press(Key.Back);
        host.Press(Key.Back);
        await host.LayoutAsync();
        Assert.That(host.Document.Package.Info.Authors, Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task Links_AreSelected_FromPackageList()
    {
        var (host, view) = await StartAsync(true);
        using var _ = host;
        Assert.That(GetLinks(view, 0).CreateLinkMenu().Items, Is.Empty);

        host.Document.Authors.Collection.Add(new AuthorInfo { Id = "a1", Name = "Анна", Surname = "Смирнова", City = "Казань" });
        host.Document.Sources.Collection.Add(new SourceInfo { Id = "s1", Author = "Даль", Title = "Толковый словарь", Year = 1880 });

        EditorHost.Click(GetLinks(view, 0).EmptyBox!);
        await host.LayoutAsync();
        var entry = GetLinks(view, 0).CreateLinkMenu().Items.OfType<MenuItem>().Single();
        Assert.That((string)entry.Header!, Does.Contain("Анна").And.Contain("Смирнова"));
        host.ClickMenu(GetLinks(view, 0).CreateLinkMenu(), (string)entry.Header!);
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Authors, Is.EqualTo(new[] { "@a1" }));

        // A link is shown as a name and cannot be spoiled by typing
        var box = GetBoxes(GetLinks(view, 0))[0];
        Assert.That(box.Text, Does.StartWith("(").And.Contain("Смирнова"));
        Assert.That(box.IsReadOnly, Is.True);

        EditorHost.Click(GetLinks(view, 1).EmptyBox!);
        host.ClickMenu(GetLinks(view, 1).CreateLinkMenu(), EditorHost.GetHeaders(GetLinks(view, 1).CreateLinkMenu())[0]);
        await host.LayoutAsync();
        GetBoxes(GetLinks(view, 1))[0].Focus();

        // The clarification is joined with the title in the game
        host.Dialogs.Text = "с. 15";
        host.ClickMenu(GetLinks(view, 1).CreateLinkMenu(), "Уточнить источник…");
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Sources, Is.EqualTo(new[] { "@s1#, с. 15" }));
        Assert.That(GetBoxes(GetLinks(view, 1))[0].Text, Does.StartWith("(Даль. Толковый словарь").And.EndsWith("), с. 15"));
        await host.ScreenshotAsync("editors-info-links");

        host.Dialogs.Text = "";
        host.ClickMenu(GetLinks(view, 1).CreateLinkMenu(), "Уточнить источник…");
        Assert.That(host.Question.Info.Sources, Is.EqualTo(new[] { "@s1" }));
        host.Dialogs.Text = null;
        host.ClickMenu(GetLinks(view, 1).CreateLinkMenu(), "Уточнить источник…");
        Assert.That(host.Question.Info.Sources, Is.EqualTo(new[] { "@s1" }));

        host.ClickMenu(GetLinks(view, 1).CreateLinkMenu(), "Заменить ссылку текстом");
        await host.LayoutAsync();
        Assert.That(host.Question.Info.Sources[0], Does.StartWith("Даль. Толковый словарь"));
        Assert.That(GetBoxes(GetLinks(view, 1))[0].IsReadOnly, Is.False);

        for (var i = 0; i < 4; i++)
        {
            host.Undo();
        }

        Assert.That(host.Question.Info.Sources, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Buttons_AppearUnderPointer()
    {
        var (host, view) = await StartAsync(false);
        using var _ = host;
        var opened = new List<string>();
        MediaPlayback.ExternalOpener = opened.Add;
        host.Question.Info.Sources.Add("https://example.com/");
        await host.LayoutAsync();
        var row = GetLinks(view, 0);
        Assert.That(row.Buttons, Is.Null);

        EditorHost.Click(row);
        await host.LayoutAsync();
        Assert.That(row.Buttons!.Children.OfType<Button>().Select(ToolTip.GetTip), Is.EqualTo(new[] { "Открыть ссылку" }));
        EditorHost.Click(row.Buttons.Children[0]);
        Assert.That(opened, Is.EqualTo(new[] { "https://example.com/" }));

        host.Document.Sources.Collection.Add(new SourceInfo { Id = "s1", Title = "Книга" });
        host.Question.Info.Sources[0] = "Другая книга";
        EditorHost.Click(host.Window, 500, 500);
        EditorHost.Click(row);
        await host.LayoutAsync();
        Assert.That(row.Buttons!.Children.OfType<Button>().Select(ToolTip.GetTip), Is.EqualTo(new[] { "Выбрать из списка пакета" }));

        // The menu contains the only book of the package
        EditorHost.Click(row.Buttons.Children[0]);
        await host.LayoutAsync();
        host.Press(Key.Enter);
        Assert.That(host.Question.Info.Sources, Is.EqualTo(new[] { "@s1" }));
    }
}
