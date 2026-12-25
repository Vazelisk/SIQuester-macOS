using SIPackages;
using SIPackages.Core;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Tests.Helpers;
using System.Text;
using System.Text.RegularExpressions;
using Utils.Commands;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Performs long random sequences of operations with files and questions and checks that the document, its history and the saved package are always consistent.
/// </summary>
[TestFixture]
internal sealed class RandomOperationsTests
{
    private const int StepCount = 60;

    /// <summary>
    /// Other sequences can be checked by setting the first seed and the number of seeds, e.g. "1000 200".
    /// </summary>
    private static IEnumerable<int> Seeds
    {
        get
        {
            var range = (Environment.GetEnvironmentVariable("SIQ_RANDOM_SEEDS") ?? "1 12").Split(' ');
            return Enumerable.Range(int.Parse(range[0]), int.Parse(range[1]));
        }
    }

    private static readonly string[] Names = ["a.png", "b.png", "A.png", "c.jpg", "кадр 1.png", "with space.png", "sub/name.png", "%41.png", "name", "a_1.png"];

    /// <summary>
    /// Everything that the user sees: package content and files.
    /// </summary>
    private sealed record State(string Xml, SortedDictionary<string, string> Files)
    {
        public override string ToString() => $"{string.Join(", ", Files.Select(file => $"{file.Key}={file.Value}"))}\n{Xml}";
    }

    private PackageLab _lab = null!;
    private Random _random = null!;
    private QDocument _document = null!;
    private string _path = null!;
    private int _content;

    /// <summary>
    /// States after each operation. The current one is defined by the position: operations after it have been undone.
    /// </summary>
    private readonly List<State> _history = [];
    private int _position;

    private bool _isRestored;

    private readonly List<string> _log = [];

    [SetUp]
    public void Setup() => _lab = new PackageLab();

    [TearDown]
    public void TearDown() => _lab.Dispose();

    [Test]
    public void Document_IsAlwaysConsistent([ValueSource(nameof(Seeds))] int seed) => UiLoop.Run(async () =>
    {
        _random = new Random(seed);
        _path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2), ("c.jpg", 3));
        _document = _lab.Open(_path);
        _content = 10;
        _log.Clear();
        ResetHistory(false);

        try
        {
            for (var i = 0; i < StepCount; i++)
            {
                await ExecuteAsync();
                Assert.That(_lab.Reports, Is.Empty);
            }

            await SaveAsync();
            _document.Dispose();
        }
        catch (Exception exc) when (exc is not SuccessException)
        {
            throw new Exception($"Seed {seed}:\n{string.Join('\n', _log)}", exc);
        }
    });

    private Task ExecuteAsync()
    {
        switch (_random.Next(16))
        {
            case 0 or 1:
                Change("add", () => _document.Images.AddFile(CreateFile(), GetName()));
                break;

            case 2 or 3:
                if (GetPicture() is { } renamed)
                {
                    var name = GetName();
                    Change($"rename {renamed.Model.Name} to {name}", () => renamed.Model.Name = name);
                }

                break;

            case 4 or 5:
                if (GetPicture() is { } deleted)
                {
                    Change($"delete {deleted.Model.Name}", () => _document.Images.DeleteItem.Execute(deleted));
                }

                break;

            case 6:
                if (GetPicture() is { } replaced)
                {
                    Change($"replace {replaced.Model.Name}", () => _document.Images.ReplaceFile(replaced, CreateFile()));
                }

                break;

            case 7:
                if (GetQuestion() is { } question)
                {
                    Change("delete a question", () => question.Remove!.Execute(null));
                }

                break;

            case 8:
                if (GetQuestion() is { } original)
                {
                    Change("clone a question", () => original.Clone.Execute(null));
                }

                break;

            case 9:
                if (GetQuestion() is { } changed && GetPicture() is { } inserted)
                {
                    Change($"insert {inserted.Model.Name}", () => changed.Parameters
                        .First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue!
                        .Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = inserted.Model.Name })));
                }

                break;

            case 10 or 11:
                Move("undo", _document.OperationsManager.Undo, -1);
                break;

            case 12:
                Move("redo", _document.OperationsManager.Redo, 1);
                break;

            case 13:
                return SaveAsync();

            case 14:
                return ReopenAsync();

            case 15:
                return CrashAsync();
        }

        return Task.CompletedTask;
    }

    #region Operations

    private void Change(string description, Action action)
    {
        _log.Add(description);
        action();

        var state = GetState();

        // An operation can have no effect, e.g. when the new name is already used
        if (state.ToString() != _history[_position].ToString())
        {
            _history.RemoveRange(_position + 1, _history.Count - _position - 1);
            _history.Add(state);
            _position++;
        }
    }

    private void Move(string description, SimpleCommand command, int offset)
    {
        var position = _position + offset;

        if (position == -1 && _isRestored)
        {
            return; // Restoring can be undone too, but it is not checked here
        }

        Assert.That(command.CanBeExecuted, Is.EqualTo(position >= 0 && position < _history.Count), $"Can {description}");

        if (!command.CanBeExecuted)
        {
            return;
        }

        _log.Add(description);
        command.Execute(null);
        _position = position;
        CheckState();
    }

    private async Task SaveAsync()
    {
        if (_random.Next(3) == 0)
        {
            _path = _lab.PathOf($"copy{_log.Count}.siq");
        }

        _log.Add($"save to {Path.GetFileName(_path)}");
        await _document.SaveAsInternalAsync(_path);
        Assert.That(_document.Changed, Is.False);
        CheckState();

        var saved = _lab.OpenUnlocked(_path);
        AssertEqual(GetState(saved), _history[_position]);
        saved.Dispose();
    }

    private async Task ReopenAsync()
    {
        await SaveAsync();

        _log.Add("reopen");
        _document.Dispose();
        _document = _lab.Open(_path);
        CheckState();
        ResetHistory(false);
    }

    private async Task CrashAsync()
    {
        if (!_document.Changed)
        {
            return;
        }

        _log.Add("crash");
        await PackageLab.CrashAsync(_document);
        _document = _lab.Open(_path);
        await _document.RestoreFromFolderAsync(AutoSaveStorage.Find(_path)!);
        CheckState();
        ResetHistory(true);
    }

    #endregion

    private string CreateFile()
    {
        var content = ++_content;
        return _lab.CreateFile("new.png", (byte)(content >> 8), (byte)content);
    }

    private string GetName() => Names[_random.Next(Names.Length)];

    private MediaItemViewModel? GetPicture()
    {
        var files = _document.Images.Files;
        return files.Count == 0 ? null : files[_random.Next(files.Count)];
    }

    private QuestionViewModel? GetQuestion()
    {
        var questions = _document.Package.Rounds[0].Themes[0].Questions;
        return questions.Count == 0 ? null : questions[_random.Next(questions.Count)];
    }

    private void ResetHistory(bool isRestored)
    {
        _isRestored = isRestored;
        _history.Clear();
        _history.Add(GetState());
        _position = 0;
    }

    private State GetState() => GetState(_document);

    private static State GetState(QDocument document)
    {
        using var stream = new MemoryStream();
        document.Document.SaveXml(stream);

        // The list of files with their hashes is updated when the package is saved
        var xml = Regex.Replace(Encoding.UTF8.GetString(stream.ToArray()), "<files>.*?</files>", "", RegexOptions.Singleline);

        return new State(
            xml,
            new SortedDictionary<string, string>(
                document.Images.Files.ToDictionary(file => file.Model.Name, file => Convert.ToHexString(PackageLab.Read(document.Images, file.Model.Name)!)),
                StringComparer.Ordinal));
    }

    private void CheckState() => AssertEqual(GetState(), _history[_position]);

    private static void AssertEqual(State actual, State expected) => Assert.That(actual.ToString(), Is.EqualTo(expected.ToString()));
}
