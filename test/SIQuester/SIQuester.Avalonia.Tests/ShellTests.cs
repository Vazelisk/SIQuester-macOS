using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using System.Collections.Concurrent;
using System.Net;

namespace SIQuester.Mac.Tests;

internal sealed class ShellTests
{
    [AvaloniaTest]
    public async Task StartPage_IsShown_WhenThereAreNoDocuments()
    {
        using var host = await AppHost.StartAsync();

        Assert.That(host.Main.DocList, Is.Empty);
        await host.ScreenshotAsync("shell-start");
    }

    [AvaloniaTest]
    public async Task ApplicationMenu_IsFilled_InTheObjectExportedToTheSystem()
    {
        // macOS shows the menu which exists right after Application.Initialize. A menu assigned later is ignored
        var menu = NativeMenu.GetMenu(Application.Current!);
        using var host = await AppHost.StartAsync();

        Assert.That(menu, Is.Not.Null);
        Assert.That(NativeMenu.GetMenu(Application.Current!), Is.SameAs(menu));
        Assert.That(menu!.Items.OfType<NativeMenuItem>().Select(item => item.Header), Does.Contain("Завершить SIQuester").And.Contain("О программе SIQuester"));
    }

    [AvaloniaTest]
    public async Task RecentFiles_AreRecognizable_InMenu()
    {
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);

        for (var i = 1; i <= 3; i++)
        {
            host.Main.Settings.History.Add($"/Users/ivan/Documents/SIGame/Угадай место по кадрам/Угадай_место_по_кадрам. Выпуск {i}.siq");
        }

        await user.ClickAsync("Открыть недавние");
        await host.ScreenshotAsync("shell-recent");

        for (var i = 1; i <= 3; i++)
        {
            // The start page under the menu contains the same names, the menu is above it
            var name = (TextBlock)user.Find($"Угадай_место_по_кадрам. Выпуск {i}.siq");
            Assert.That(name.FindAncestor<MenuItem>(), Is.Not.Null);
            Assert.That(name.TextLayout.TextLines.Any(line => line.HasCollapsed || line.HasOverflowed), Is.False, "The name is cut");
        }
    }

    [AvaloniaTest]
    public async Task Help_IsOpened_ByF1()
    {
        using var host = await AppHost.StartAsync();
        var help = NativeMenu.GetMenu(host.Window)!.Items.OfType<NativeMenuItem>().Last().Menu!.Items.OfType<NativeMenuItem>().First();

        Assert.That((help.Header, help.Gesture), Is.EqualTo(("Как использовать программу…", new KeyGesture(Key.F1))));
    }

    [AvaloniaTest]
    public async Task FilesOfOtherRunningCopy_AreNotTouched()
    {
        using (await AppHost.StartAsync())
        {
            // Creates folders
        }

        var folder = AutoSaveStorage.GetFolder("document of another copy");
        AutoSaveStorage.Write(folder, "", "<package />"u8.ToArray(), new MediaChanges());
        var picture = TestPictures.Create(Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, "picture of another copy.png"));

        using (new FileStream(Path.Combine(TestEnvironment.DataFolder, "running.lock"), FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read))
        {
            using (var host = await AppHost.StartAsync())
            {
                await host.LayoutAsync(300);
                Assert.That(host.Messages, Is.Empty, "The document is opened in another copy");
            }

            Assert.That(File.Exists(picture), Is.True);
        }

        using (var host = await AppHost.StartAsync())
        {
            host.Answer = (_, buttons) => buttons.First(button => button.Title == "Удалить").Result;
            await host.WaitAsync(() => host.Messages.Count == 1);
        }

        Assert.That(File.Exists(picture), Is.False);
        Assert.That(Directory.Exists(folder), Is.False);
    }

    [AvaloniaTest]
    public async Task DamagedPackage_OffersAutosave()
    {
        using var host = await AppHost.StartAsync();
        var path = Path.Combine(TestEnvironment.CreateFolder(), "Кино.siq");
        File.WriteAllText(path, "Это не пакет");
        var folder = AutoSaveStorage.GetFolder("damaged package");
        AutoSaveStorage.Write(folder, path, "<package />"u8.ToArray(), new MediaChanges());
        IReadOnlyList<DialogButton> buttons = [];

        host.Answer = (_, items) =>
        {
            buttons = items;
            return items.First(button => button.IsCancel).Result;
        };

        host.Main.Open.Execute(path);
        await host.WaitAsync(() => host.Messages.Count == 1);
        Directory.Delete(folder, true);
        Assert.That(host.Messages[0], Does.Contain("(открыв его как архив) или получить данные из автосохранения. Если"));
        Assert.That(buttons.Select(button => button.Title), Is.EqualTo(new[] { "Закрыть", "Открыть папку с логами", "Открыть папку автосохранений" }));
        Assert.That(buttons.Select(button => button.IsDefault), Is.EqualTo(new[] { false, false, true }), "The main button is the rightmost one, as in other dialogs");
    }

    [AvaloniaTest]
    public async Task Start_DoesNotUseNetwork()
    {
        var proxy = new RecordingProxy();
        var previousProxy = HttpClient.DefaultProxy;
        HttpClient.DefaultProxy = proxy;

        try
        {
            using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
            await host.LayoutAsync(1000);
        }
        finally
        {
            HttpClient.DefaultProxy = previousProxy;
        }

        Assert.That(proxy.Addresses, Is.Empty);
    }

    /// <summary>
    /// Remembers requested addresses. Nothing is sent.
    /// </summary>
    private sealed class RecordingProxy : IWebProxy
    {
        public ConcurrentBag<Uri> Addresses { get; } = [];

        public ICredentials? Credentials { get; set; }

        public Uri? GetProxy(Uri destination)
        {
            Addresses.Add(destination);
            return new Uri("http://127.0.0.1:9");
        }

        public bool IsBypassed(Uri host) => false;
    }

    [AvaloniaTest]
    public async Task FilesDroppedOnStartPage_AreOpened()
    {
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        var text = Path.Combine(TestEnvironment.CreateFolder(), "Вопросы.txt");
        File.WriteAllText(text, "Тема\n100. Вопрос\nОтвет: ответ");

        await user.DropFilesAsync(new Point(200, 300), TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), text);
        await host.WaitAsync(() => host.Main.DocList.Any(item => item is QDocument) && host.Main.DocList.Any(item => item is ImportTextViewModel));
        Assert.That(host.Main.DocList, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task ShortcutsOfDocument_WorkInDialog()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var user = new TestUser(host);
        host.Document.ExportDinabank.Execute(null);
        await host.LayoutAsync(300);

        await user.PressAsync(Key.F, command: true);
        Assert.That((host.Window.FocusManager?.GetFocusedElement() as Control)?.FindAncestor<ExportView>(), Is.Not.Null, "The search field of the dialog");

        await user.PressAsync(Key.W, command: true);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(1), "Only the dialog is closed");
        Assert.That(host.Document.Dialog, Is.Null);

        await user.PressAsync(Key.W, command: true);
        Assert.That(host.Main.DocList, Is.Empty);
    }

    [AvaloniaTest]
    public async Task WindowPlacement_IsRemembered()
    {
        using var host = await AppHost.StartAsync();
        File.Delete(Path.Combine(TestEnvironment.DataFolder, "window.json")); // It could be written by another test

        Window Open()
        {
            var window = new Window { Width = 1000, Height = 700, MinWidth = 500 };
            WindowPlacement.Attach(window);
            window.Show();
            return window;
        }

        var window = Open();
        Assert.That(window.ClientSize, Is.EqualTo(new Size(1000, 700)), "There is nothing to restore at the first launch");
        window.Width = 820;
        window.Height = 640;
        window.Position = new PixelPoint(70, 50);
        await host.LayoutAsync();
        window.Close();

        window = Open();
        await host.LayoutAsync();
        Assert.That(window.ClientSize, Is.EqualTo(new Size(820, 640)));
        Assert.That(window.Position, Is.EqualTo(new PixelPoint(70, 50)));

        window.Position = new PixelPoint(-5000, 50); // The display has been disconnected
        await host.LayoutAsync();
        window.Close();

        window = Open();
        Assert.That(window.Position.X, Is.GreaterThanOrEqualTo(0));
        window.Close();
    }

    [AvaloniaTest]
    public async Task Package_IsOpened_FromCommandLine()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

        Assert.That(host.Document.QuestionCount, Is.EqualTo(35));
        await host.ScreenshotAsync("shell-document");
    }
}
