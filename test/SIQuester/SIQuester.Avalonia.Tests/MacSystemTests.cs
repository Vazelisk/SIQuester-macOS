using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tests.Helpers;
using System.Diagnostics;

#pragma warning disable CA1416 // The code for macOS works with an imitation of its library

namespace SIQuester.Mac.Tests;

/// <summary>
/// Requests to AppKit: their order, memory and exceptions. Declarations are checked by SpellingInteropTests.
/// </summary>
internal sealed class MacSystemTests
{
    private FakeObjectiveC _system = null!;

    [SetUp]
    public void SetUp()
    {
        AppEnvironment.Initialize();
        _system = new FakeObjectiveC();
    }

    [TearDown]
    public void TearDown() => _system?.Dispose(); // It is not created where these tests are skipped

    #region Spelling

    [Test]
    public void SpellingEngine_FollowsRulesOfMemory()
    {
        _system.IsMisspelled = (word, dictionary) => word == "превет" || word == "colour" && dictionary == "en";

        using (var engine = new MacSpellingEngine())
        {
            Assert.Multiple(() =>
            {
                Assert.That(engine.Languages, Is.EquivalentTo(new[] { "ru", "en" }));
                Assert.That((engine.IsCorrect("привет", "ru"), engine.IsCorrect("превет", "ru"), engine.IsCorrect("colour", "en")), Is.EqualTo((true, false, true)));
                Assert.That(engine.GetSuggestions("превет", "ru"), Is.EqualTo(new[] { "привет" }));

                _system.Guesses = null;
                Assert.That(engine.GetSuggestions("ыыы", "ru"), Is.Empty);
            });

            engine.Learn("превет");
            engine.Ignore("ёж 😀");
        }

        Assert.Multiple(() =>
        {
            Assert.That(_system.Errors, Is.Empty);
            Assert.That(_system.PoolCount, Is.Zero);
            Assert.That(_system.Objects.Select(item => item.Type), Is.EqualTo(new[] { "NSSpellChecker" }), "Everything else is released");
            Assert.That(_system.Messages, Does.Contain("check colour en_GB 42").And.Contain("learn превет").And.Contain("ignore ёж 😀 42").And.Contain("close 42"));
        });
    }

    [TestCase("checkSpellingOfString:startingAt:language:wrap:inSpellDocumentWithTag:wordCount:")]
    [TestCase("sharedSpellChecker")]
    public void UnknownMessage_IsNotSent(string selector)
    {
        _system.UnknownSelectors.Add(selector);
        Assert.That(() => new MacSpellingEngine(), Throws.TypeOf<PlatformNotSupportedException>().With.Message.Contains(selector));
        Assert.That((_system.Errors.Count, _system.PoolCount), Is.EqualTo((0, 0)));
    }

    /// <summary>
    /// Services of other programs and a damaged clipboard can lead to an exception here, Chromium and Telegram catch it: https://codereview.chromium.org/8883040.
    /// </summary>
    [Test]
    public void BrokenSpellChecker_DoesNotTerminateApplication()
    {
        _system.IsSpellCheckerBroken = true;
        Assert.That(() => new MacSpellingEngine(), Throws.TypeOf<PlatformNotSupportedException>());
        Assert.That(_system.Errors, Is.Empty);
        Assert.That((_system.Objects.Count(), _system.PoolCount), Is.EqualTo((0, 0)));
    }

    #endregion

    #region Edit menu

    /// <summary>
    /// Menus of the application as Avalonia changes them: https://github.com/AvaloniaUI/Avalonia/blob/12.1.6/native/Avalonia.Native/src/OSX/AvnWindow.mm (from line 114).
    /// </summary>
    private sealed class AvaloniaMenus
    {
        private readonly FakeObjectiveC _system;
        private readonly FakeObjectiveC.FakeMenuItem _applicationItem;

        public FakeObjectiveC.FakeMenu ApplicationMenu { get; }

        public FakeObjectiveC.FakeMenu WindowMenu { get; }

        public AvaloniaMenus(FakeObjectiveC system)
        {
            _system = system;
            ApplicationMenu = system.CreateMenu("");
            WindowMenu = system.CreateMenu("");
            _applicationItem = system.CreateMenuItem("SIQuester");
            system.AddItem(ApplicationMenu, _applicationItem);

            foreach (var title in new[] { "Файл", "Правка", "Справка" })
            {
                system.AddItem(WindowMenu, system.CreateMenuItem(title));
            }

            system.MainMenu = ApplicationMenu;
        }

        /// <summary>
        /// windowDidResignKey: the window has lost the keyboard. A tool window has no own menu, so the same happens when it gets the keyboard.
        /// </summary>
        public void ShowApplicationMenuOnly()
        {
            _system.RemoveItem(_applicationItem.Menu!, _applicationItem);
            _system.AddItem(ApplicationMenu, _applicationItem);
            _system.MainMenu = ApplicationMenu;
        }

        /// <summary>
        /// becomeKeyWindow: the main window has got the keyboard.
        /// </summary>
        public void ShowWindowMenu()
        {
            _system.RemoveItem(_applicationItem.Menu!, _applicationItem);
            _system.AddItem(WindowMenu, _applicationItem);
            WindowMenu.MenuItems.Remove(_applicationItem);
            WindowMenu.MenuItems.Insert(0, _applicationItem);
            _system.MainMenu = WindowMenu;
        }
    }

    private static IDisposable ShowEditMenu() => (IDisposable)Activator.CreateInstance(typeof(SystemEditMenu), true)!;

    /// <summary>
    /// The menu is updated by a timer.
    /// </summary>
    private static async Task WaitAsync()
    {
        for (var start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start).TotalMilliseconds < 250;)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTest]
    public async Task EditMenu_ExistsWhilePanelIsOpened()
    {
        var menus = new AvaloniaMenus(_system);
        menus.ShowWindowMenu();

        using (ShowEditMenu())
        {
            await WaitAsync();
            Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester, Файл, Правка, Справка"), "The panel has not been shown yet");

            menus.ShowApplicationMenuOnly();
            await WaitAsync();
            Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester, Правка"));

            var items = _system.MainMenu!.MenuItems[1].Submenu!.MenuItems;
            Assert.That(string.Join(" ", items.Select(item => item.Action + item.Key)), Is.EqualTo("undo:z redo:Z cut:x copy:c paste:v selectAll:a"));

            menus.ShowWindowMenu(); // The panel is closed, and the program gets the result a bit later
            await WaitAsync();
            Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester, Файл, Правка, Справка"));
        }

        menus.ShowApplicationMenuOnly();

        Assert.Multiple(() =>
        {
            Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester"));
            Assert.That(_system.Errors, Is.Empty);
            Assert.That(_system.PoolCount, Is.Zero);
            Assert.That(_system.Objects.Count(item => item.Type == "NSMenu"), Is.EqualTo(2), "The menu is released");
        });
    }

    /// <summary>
    /// The first item of the main menu is shown as the menu of the application, so "Edit" must never be there.
    /// </summary>
    /// <param name="isOtherWindowClicked">The user clicks another window while the panel is opened, and then the panel again.</param>
    [AvaloniaTest]
    public async Task EditMenu_IsAfterApplicationMenu([Values] bool isOtherWindowClicked)
    {
        var menus = new AvaloniaMenus(_system); // A tool window has the keyboard

        using (ShowEditMenu())
        {
            await WaitAsync();

            if (isOtherWindowClicked)
            {
                menus.ShowWindowMenu();
                await WaitAsync();
            }

            menus.ShowApplicationMenuOnly();
            await WaitAsync();
            Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester, Правка"));
        }

        Assert.That(($"{_system.MainMenu}", _system.Errors.Count), Is.EqualTo(("SIQuester", 0)));
    }

    /// <summary>
    /// The next panel is opened at once, while the first one is being closed.
    /// </summary>
    [AvaloniaTest]
    public async Task EditMenu_WorksForNextPanel()
    {
        var menus = new AvaloniaMenus(_system);

        for (var i = 0; i < 3; i++)
        {
            using (ShowEditMenu())
            {
                menus.ShowApplicationMenuOnly();
                await WaitAsync();
                Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester, Правка"));
            }
        }

        var first = ShowEditMenu();
        await WaitAsync();
        using var second = ShowEditMenu();
        await WaitAsync();
        first.Dispose();
        await WaitAsync();
        Assert.That($"{_system.MainMenu}", Is.EqualTo("SIQuester, Правка"));
        Assert.That(_system.Errors, Is.Empty);
    }

    #endregion
}
