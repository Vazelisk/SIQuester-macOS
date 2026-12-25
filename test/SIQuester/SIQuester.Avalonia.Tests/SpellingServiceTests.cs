using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Start and failures of system dictionaries, requests to them.
/// </summary>
internal sealed class SpellingServiceTests
{
    private const string Russian = SpellingLanguages.Russian;
    private const string English = SpellingLanguages.English;

    private AppSettings _settings = null!;
    private FakeSpellingEngine _engine = null!;
    private SpellingService _service = null!;
    private int _createdCount;
    private long _logLength;

    [SetUp]
    public void SetUp()
    {
        AppEnvironment.Initialize();
        _settings = AppSettings.Create();
        _createdCount = 0;
        _logLength = File.Exists(FileLog.CurrentFile) ? new FileInfo(FileLog.CurrentFile).Length : 0;
        Install(new FakeSpellingEngine());
    }

    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    private void Install(FakeSpellingEngine engine)
    {
        _engine = engine;

        SpellingService.EngineFactory = () =>
        {
            _createdCount++;
            return engine;
        };
    }

    private SpellingService Start()
    {
        _service = new SpellingService(_settings);
        _service.Start();
        Dispatcher.UIThread.RunJobs();
        return _service;
    }

    /// <summary>
    /// Lines written to the log by the test.
    /// </summary>
    private string ReadLog()
    {
        if (!File.Exists(FileLog.CurrentFile))
        {
            return "";
        }

        using var stream = new FileStream(FileLog.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(_logLength, SeekOrigin.Begin);
        return new StreamReader(stream).ReadToEnd();
    }

    [AvaloniaTest]
    public void Dictionaries_AreLoaded()
    {
        var isMarked = true;
        _engine.Requesting = _ => isMarked &= _service.IsRequestMarked;

        using var service = Start();

        Assert.Multiple(() =>
        {
            Assert.That(service.IsEnabled, Is.True);
            Assert.That(isMarked, Is.True, "A failure of the first requests must be noticed at the next start");
            Assert.That(service.IsRequestMarked, Is.False);
            Assert.That(_engine.Requests, Has.Count.EqualTo(6), "A right word, a mistake and its corrections in every language");
            Assert.That(ReadLog(), Does.Contain("|Spelling: ru, en"));
        });
    }

    [AvaloniaTest]
    public void PreviousCrash_TurnsCheckingOff_UntilUserTurnsItOn()
    {
        File.WriteAllBytes(SpellingService.MarkerFile, [1]);

        using (var service = Start())
        {
            Assert.That((_createdCount, _settings.SpellChecking, service.IsEnabled, service.IsAvailable), Is.EqualTo((0, false, false, true)));
            Assert.That(service.IsKnown("превет", Russian), Is.True);
            Assert.That(ReadLog(), Does.Contain("|Warning|SpellingService|The previous session was terminated"));
        }

        using (var service = Start())
        {
            Assert.That(_createdCount, Is.Zero, "The setting stays turned off");

            // The user turns it on in the settings
            _settings.SpellChecking = true;
            Dispatcher.UIThread.RunJobs();
            Assert.That((_createdCount, service.IsEnabled, service.IsKnown("превет", Russian)), Is.EqualTo((1, true, false)));
        }

        using (var service = Start())
        {
            Assert.That((_createdCount, service.IsEnabled), Is.EqualTo((2, true)), "The next session works as usual");
        }
    }

    [AvaloniaTest]
    public void Exception_TurnsCheckingOffForSession([Values(1, 2, 6, 7)] int failedRequest)
    {
        _engine.Requesting = _ =>
        {
            if (_engine.Requests.Count == failedRequest - 1)
            {
                throw new InvalidOperationException("Dictionaries are broken");
            }
        };

        using var service = Start();
        Assert.That(service.IsKnown("превет", Russian), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That((service.IsEnabled, service.IsAvailable, _settings.SpellChecking), Is.EqualTo((false, false, true)), "The setting is used again in the next session");
            Assert.That(service.GetSuggestions("превет", Russian), Is.Empty);
            Assert.That(_engine.IsDisposed, Is.True);
            Assert.That(RequestMarker.IsLeft(SpellingService.MarkerFile), Is.False);
            Assert.That(ReadLog(), Does.Contain("Dictionaries are broken"));
            Assert.That(ReadLog(), Does.Not.Contain("|Error|"), "The smoke test treats errors in the log as a failure of the application");
        });
    }

    [AvaloniaTest]
    public void AbsentEngine_ChecksNothing()
    {
        SpellingService.EngineFactory = null;
        using var service = Start();
        Assert.That((service.IsAvailable, service.IsEnabled, service.IsKnown("превет", Russian)), Is.EqualTo((false, false, true)));
        Assert.That(File.Exists(SpellingService.MarkerFile), Is.False);
    }

    [AvaloniaTest]
    public void NoDictionaries_NothingIsChecked()
    {
        Install(new FakeSpellingEngine { Languages = [] });
        using var service = Start();
        Assert.That((service.IsAvailable, service.IsEnabled, _engine.IsDisposed), Is.EqualTo((false, false, true)));
        Assert.That(ReadLog(), Does.Contain("There are no Russian and English dictionaries"));
    }

    /// <summary>
    /// If a dictionary has not been loaded, all words would be underlined.
    /// </summary>
    [AvaloniaTest]
    public void UnreliableDictionary_IsNotUsed()
    {
        _engine.UnknownWords.Add("привет");
        using var service = Start();
        Assert.That(service.IsKnown("превет", Russian), Is.True);
        Assert.That(service.IsKnown("hoome", English), Is.False);
        Assert.That(ReadLog(), Does.Contain("|Spelling: en"));
    }

    [AvaloniaTest]
    public void TurnedOffSetting_LoadsNothing()
    {
        _settings.SpellChecking = false;
        using var service = Start();
        Assert.That((_createdCount, service.IsAvailable, service.IsEnabled), Is.EqualTo((0, true, false)));

        var changeCount = 0;
        service.Changed += () => changeCount++;
        _settings.SpellChecking = true;
        Dispatcher.UIThread.RunJobs();
        Assert.That((_createdCount, service.IsEnabled, changeCount), Is.EqualTo((1, true, 2)), "Texts are checked when the dictionaries are ready");

        _settings.SpellChecking = false;
        Assert.That((service.IsEnabled, service.IsKnown("превет", Russian), changeCount), Is.EqualTo((false, true, 3)));

        _settings.SpellChecking = true;
        Assert.That((service.IsEnabled, _createdCount), Is.EqualTo((true, 1)), "The dictionaries stay in memory");
    }

    [AvaloniaTest]
    public void Word_IsRequestedOnce()
    {
        using var service = Start();
        _engine.Requests.Clear();

        for (var i = 0; i < 3; i++)
        {
            Assert.That((service.IsKnown("превет", Russian), service.IsKnown("корова", Russian)), Is.EqualTo((false, true)));
        }

        Assert.That(_engine.Requests, Is.EqualTo(new[] { "превет", "прёвет", "превёт", "прёвёт", "корова" }));
    }

    [TestCase("елка", "елка")] // Only "ёлка" is in the dictionary
    [TestCase("ёлка", "ёлка")] // Only "елка" is there
    [TestCase("Шел", "Шел")]
    [TestCase("трехколесный", "трехколесный", "трёхколесный", "трехколёсный")]
    [AvaloniaTest]
    public void LettersEAndYo_AreInterchangeable(string word, params string[] unknownSpellings)
    {
        _engine.UnknownSpellings.UnionWith(unknownSpellings);
        using var service = Start();
        Assert.That(service.IsKnown(word, Russian), Is.True);
    }

    [AvaloniaTest]
    public void Case_IsKeptInCorrections()
    {
        using var service = Start();
        Assert.That(service.IsKnown("МОСКВА", Russian), Is.True);
        Assert.That(_engine.Requests[^1], Is.EqualTo("Москва"), "There are no names in upper case in dictionaries");

        Assert.That(service.GetSuggestions("превет", Russian), Is.EqualTo(new[] { "привет", "приветы", "привита", "примет", "предмет", "превед" }));
        Assert.That(service.GetSuggestions("Превет", Russian)[0], Is.EqualTo("Привет"));
        Assert.That(service.GetSuggestions("ПРЕВЕТ", Russian)[0], Is.EqualTo("ПРИВЕТ"));
        Assert.That(service.GetSuggestions("россии", Russian), Is.EqualTo(new[] { "России" }));
        Assert.That(service.GetSuggestions("ведмедь", Russian), Is.Empty);
    }

    /// <summary>
    /// The system can apply a word with a delay, but the user must see the result at once.
    /// </summary>
    [AvaloniaTest]
    public void AcceptedWord_IsKnownAtOnce()
    {
        using var service = Start();
        var changeCount = 0;
        service.Changed += () => changeCount++;
        Assert.That((service.IsKnown("превет", Russian), service.IsKnown("Превет", Russian), service.IsKnown("малчик", Russian)), Is.EqualTo((false, false, false)));

        service.Learn("превет");
        Assert.That((service.IsKnown("превет", Russian), service.IsKnown("Превет", Russian), service.IsKnown("малчик", Russian)), Is.EqualTo((true, true, false)));

        service.Ignore("малчик");
        Assert.That(service.IsKnown("малчик", Russian), Is.True);
        Assert.That((_engine.Learned.Single(), _engine.Ignored.Single(), changeCount), Is.EqualTo(("превет", "малчик", 2)));
    }

    /// <summary>
    /// A word can terminate the application long after the start, and the same field would do it again in every session.
    /// </summary>
    [AvaloniaTest]
    public void AnyCrash_IsNoticedAtNextStart()
    {
        var marks = new List<bool>();

        using (var service = Start())
        {
            _engine.Requesting = _ => marks.Add(service.IsRequestMarked);
            service.IsKnown("превет", Russian);
            service.GetSuggestions("превет", Russian);
            service.Learn("превет");
            service.Ignore("малчик");
            Assert.That(marks, Has.Count.GreaterThan(4).And.All.True);
            Assert.That(service.IsRequestMarked, Is.False);
        }

        Assert.That(RequestMarker.IsLeft(SpellingService.MarkerFile), Is.False, "The application has been closed as usual");

        // The process was terminated during a request: the system closed the file without any changes
        using (var marker = RequestMarker.TryOpen(SpellingService.MarkerFile)!)
        {
            Assert.That(() => marker.Execute(marker.Dispose), Throws.TypeOf<ObjectDisposedException>());
        }

        using var next = Start();
        Assert.That((_createdCount, _settings.SpellChecking), Is.EqualTo((1, false)));
    }

    /// <summary>
    /// The application was closed by force or has failed for another reason: dictionaries were not used at that moment.
    /// </summary>
    [AvaloniaTest]
    public void CrashWithoutRequest_ChangesNothing()
    {
        using (var marker = RequestMarker.TryOpen(SpellingService.MarkerFile)!)
        {
            marker.Execute(() => { });
        }

        using var service = Start();
        Assert.That((service.IsEnabled, _settings.SpellChecking), Is.EqualTo((true, true)));
    }

    /// <summary>
    /// Two copies use the same folder. A request of one of them is not a crash for the other.
    /// </summary>
    [AvaloniaTest]
    public void OtherRunningCopy_WorksToo()
    {
        using var first = Start();
        (bool, bool, bool)? second = null;

        _engine.Requesting = _ =>
        {
            if (second == null)
            {
                second = default((bool, bool, bool));
                using var copy = new SpellingService(AppSettings.Create());
                copy.Start();
                second = (copy.IsEnabled, copy.IsKnown("малчик", Russian), first.IsRequestMarked);
            }
        };

        first.IsKnown("превет", Russian);
        Assert.That(second, Is.EqualTo((true, false, true)));
    }

    /// <summary>
    /// A request from another thread would terminate the application on a Mac.
    /// </summary>
    [AvaloniaTest]
    public void OtherThreads_CannotUseDictionaries()
    {
        using var service = Start();
        Assert.That(Task.Run(() => service.IsKnown("корова", Russian)).ContinueWith(task => task.Exception?.InnerException).Result, Is.TypeOf<InvalidOperationException>());
        Assert.That(service.IsEnabled, Is.True);
    }

    [AvaloniaTest]
    public void ClosedApplication_ReleasesDictionaries()
    {
        var service = Start();
        service.Dispose();
        Assert.That(_engine.IsDisposed, Is.True);

        _settings.SpellChecking = false;
        _settings.SpellChecking = true;
        Dispatcher.UIThread.RunJobs();
        Assert.That(_createdCount, Is.EqualTo(1));
    }
}
