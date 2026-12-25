using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Services.Export;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Creation of a new package from selected themes.
/// </summary>
internal sealed class SelectThemesTests
{
    private static async Task<(DialogHost host, SelectThemesView view)> OpenAsync(string package)
    {
        var host = await DialogHost.StartAsync(package, 1100, 700);
        return (host, await host.OpenAsync<SelectThemesView>(host.Document.SelectThemes));
    }

    private static ThemeSelection GetSelection(SelectThemesView view) => (ThemeSelection)view.root.DataContext!;

    /// <summary>
    /// Presses the "create" button and returns the new document.
    /// </summary>
    private static async Task<QDocument> CreateAsync(DialogHost host, SelectThemesView view)
    {
        await host.User.ClickAsync(view.createButton);
        await host.App.WaitAsync(() => host.App.Main.DocList.Count == 2 && host.App.Main.ActiveDocument != host.Document);
        Assert.That(host.Document.Dialog, Is.Null, "The dialog is closed after the package has been created");
        return host.App.Document;
    }

    private static byte[] ReadFile(QDocument document, string type, string name)
    {
        var info = document.GetCollectionByMediaType(type).TryGetStreamInfo(name)!;
        using var stream = info.Stream;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    [AvaloniaTest]
    public async Task Selection_CountsQuestions_AndFiles()
    {
        var (host, view) = await OpenAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

        using (host)
        {
            var selection = GetSelection(view);
            Assert.That(selection.Total, Is.EqualTo(7));
            Assert.That(selection.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 4, 3 }));
            Assert.That(selection.Rounds[0].Description, Does.StartWith("4 темы · 31 вопрос · 2,"));
            Assert.That(selection.Themes[4].Statistics.ToString(), Is.EqualTo("1 вопрос"));
            Assert.That(view.createButton.IsEffectivelyEnabled, Is.False);
            Assert.That(view.summaryText.Text, Is.EqualTo("Темы не выбраны"));

            await host.User.ClickAsync(view.allButton);
            Assert.That(selection.SelectedThemes, Has.Count.EqualTo(7));
            Assert.That(view.summaryText.Text, Does.StartWith("Выбрано: 7 тем · 34 вопроса · 2,"));
            Assert.That(view.createButton.IsEffectivelyEnabled, Is.True);
            await host.ScreenshotAsync("themes-light");

            await host.User.ClickAsync(view.noneButton);
            Assert.That(selection.HasSelection, Is.False);

            // Range as in the original editor
            view.fromBox.Value = 3;
            view.toBox.Value = 5;
            await host.User.ClickAsync(view.rangeButton);
            Assert.That(selection.Themes.Where(theme => theme.IsSelected).Select(theme => theme.Number), Is.EqualTo(new[] { 3, 4, 5 }));
            Assert.That(selection.Rounds.Select(round => round.IsSelected), Is.EqualTo(new bool?[] { null, null }));

            // The check box of a round selects its themes
            var roundBox = host.Find<CheckBox>(box => box.DataContext == selection.Rounds[1]);
            await host.User.ClickAsync(roundBox);
            await host.User.ClickAsync(roundBox);
            Assert.That(selection.Themes.Where(theme => theme.IsSelected).Select(theme => theme.Number), Is.EqualTo(new[] { 3, 4, 5, 6, 7 }));

            AppSettings.Default.Theme = ThemeOption.Dark;
            await host.ScreenshotAsync("themes-dark");
            AppSettings.Default.Theme = ThemeOption.Light;

            await host.User.PressAsync(Key.Escape);
            Assert.That(host.Document.Dialog, Is.Null);
        }
    }

    [AvaloniaTest]
    public async Task NewPackage_ContainsSelectedThemes_WithMedia()
    {
        var (host, view) = await OpenAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

        using (host)
        {
            var source = host.Document;
            var selection = GetSelection(view);
            selection.Themes[1].IsSelected = true;
            selection.Themes[5].IsSelected = true;

            var target = await CreateAsync(host, view);

            // As in the original: one round with all themes
            Assert.That(target.Package.Rounds.Select(round => (round.Model.Name, round.Model.Type)), Is.EqualTo(new[] { ("Коллекция тем", RoundTypes.Standart) }));
            Assert.That(target.Package.Rounds[0].Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Контент вопросов", "Тема 2" }));
            Assert.That(target.Package.Model.Name, Is.EqualTo("Тестовый пакет SIGame"));
            Assert.That(target.Package.Model.Info.Authors, Is.EqualTo(source.Package.Model.Info.Authors));
            Assert.That(target.Package.Model.Tags, Is.EqualTo(source.Package.Model.Tags));
            Assert.That(target.Changed, Is.True);
            Assert.That(target.Path, Is.Empty);
            Assert.That(source.Changed, Is.False, "The source package must not be changed");

            var theme = target.Package.Rounds[0].Themes[0];
            Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(source.Package.Rounds[0].Themes[1].Questions.Select(question => question.Model.Price)));

            var files = theme.Questions.SelectMany(question => question.Model.GetContent()).Where(item => item.IsRef).Select(item => (item.Type, item.Value)).Distinct().ToArray();
            Assert.That(files, Has.Length.EqualTo(8));

            foreach (var (type, name) in files)
            {
                Assert.That(ReadFile(target, type, name), Is.EqualTo(ReadFile(source, type, name)), name);
            }

            // Only used files are copied
            Assert.That(target.Images.Files.Count + target.Audio.Files.Count + target.Video.Files.Count + target.Html.Files.Count, Is.EqualTo(files.Length));

            // One undo step for every theme
            target.OperationsManager.Undo.Execute(null);
            Assert.That(target.Package.Rounds[0].Themes, Has.Count.EqualTo(1));
        }
    }

    [AvaloniaTest]
    public async Task UnsavedMedia_IsCopied_AndThePackageCanBeSaved()
    {
        var (host, view) = await OpenAsync(TestPackages.CreateSimple(rounds: 2, themes: 2));

        using (host)
        {
            var source = host.Document;
            source.Images.AddFile(TestPackages.CreatePicture("кадр №1.png"));

            source.Package.Rounds[1].Themes[0].Questions[0].Model.Parameters[QuestionParameterNames.Question].ContentValue!.Add(
                new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "кадр №1.png" });

            source.Package.Rounds[1].Info.Comments.Text = "Для игроков";
            source.Package.Rounds[1].Info.ShowmanComments.Text = "Для ведущего";

            var selection = GetSelection(view);
            selection.SelectAll(true);
            selection.KeepRounds = true;

            var target = await CreateAsync(host, view);
            Assert.That(target.Package.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "R1", "R2" }));
            Assert.That(target.Package.Rounds.Select(round => (round.Info.Comments.Text, round.Info.ShowmanComments.Text)), Is.EqualTo(new[] { ("", ""), ("Для игроков", "Для ведущего") }));
            Assert.That(target.Package.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 2, 2 }));

            var path = Path.Combine(TestEnvironment.CreateFolder(), "part.siq");
            await target.SaveAsInternalAsync(path);

            using var stream = File.OpenRead(path);
            using var saved = SIDocument.Load(stream);
            Assert.That(saved.Package.Rounds.SelectMany(round => round.Themes).Sum(theme => theme.Questions.Count), Is.EqualTo(12));

            using var content = new MemoryStream();
            await using var file = saved.Images.GetFile("кадр №1.png")!.Stream;
            await file.CopyToAsync(content);
            Assert.That(content.ToArray(), Is.EqualTo(TestPackages.Picture));
        }
    }

    [AvaloniaTest]
    public async Task PackageWithoutAuthors_StaysWithoutThem()
    {
        var (host, view) = await OpenAsync(TestPackages.CreateSimple());

        using (host)
        {
            host.Document.Package.Info.Authors.Clear();
            GetSelection(view).SelectAll(true);
            Assert.That((await CreateAsync(host, view)).Package.Info.Authors, Is.Empty);
        }
    }

    [AvaloniaTest]
    public async Task Themes_AreSelected_FromTheKeyboard()
    {
        var (host, view) = await OpenAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

        using (host)
        {
            var selection = GetSelection(view);
            int[] getSelected() => [.. selection.Themes.Where(theme => theme.IsSelected).Select(theme => theme.Number)];

            // Range
            await host.User.ClickAsync(view.toBox);
            await host.User.PressAsync(Key.A, command: true);
            await host.User.TypeAsync("2");
            await host.User.PressAsync(Key.Enter);
            Assert.That(getSelected(), Is.EqualTo(new[] { 1, 2 }));

            // Arrows and Space
            await host.User.ClickAsync(host.Find<CheckBox>(box => box.DataContext == selection.Themes[1]));
            Assert.That(getSelected(), Is.EqualTo(new[] { 1 }));
            await host.User.PressAsync(Key.Down);
            await host.User.PressAsync(Key.Down);
            await host.User.PressAsync(Key.Space);
            Assert.That(getSelected(), Is.EqualTo(new[] { 1, 4 }));

            // Enter does not change the check box
            await host.User.PressAsync(Key.Enter);
            await host.App.WaitAsync(() => host.App.Main.DocList.Count == 2);
            Assert.That(host.App.Document.Package.Rounds.Single().Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Вопросы разных типов", "HTML игры" }));
        }
    }

    [AvaloniaTest]
    public async Task ClosedDialog_StopsTheCopying()
    {
        var (host, view) = await OpenAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

        using (host)
        {
            await host.User.ClickAsync(view.allButton);

            // The user would be too slow for this small package: nothing can be copied between these two lines
            view.createButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((WorkspaceViewModel)host.Document.Dialog!).Close.Execute(null);
            Assert.That(host.Document.Dialog, Is.Null);

            // The copying is over when the view is available again
            await host.App.WaitAsync(() => view.IsEnabled);
            await host.App.LayoutAsync();
            Assert.That(host.App.Main.DocList, Is.EqualTo(new[] { host.Document }));
            Assert.That(host.App.Messages, Is.Empty);
        }
    }

    [AvaloniaTest]
    public async Task AuthorLinks_AreKept()
    {
        var (host, view) = await OpenAsync(TestPackages.CreateSimple());

        using (host)
        {
            var source = host.Document;
            source.Authors.Collection.Add(new AuthorInfo { Id = "a1", Name = "Иван", Surname = "Петров" });
            source.Package.Rounds[0].Themes[0].Questions[1].Model.Info.Authors.Add("@a1");

            GetSelection(view).SelectAll(true);
            var target = await CreateAsync(host, view);

            var authors = target.Package.Rounds[0].Themes[0].Questions[1].Model.Info.Authors;
            Assert.That(target.Document.ResolveAuthors(authors), Is.EqualTo(source.Document.ResolveAuthors(authors)));
            Assert.That(target.Authors.Collection.Select(author => author.Id), Is.EqualTo(new[] { "a1" }));
        }
    }
}
