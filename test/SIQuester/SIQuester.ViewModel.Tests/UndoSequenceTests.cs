using SIPackages;
using SIPackages.Core;
using SIQuester.ViewModel.Tests.Helpers;
using System.Text;
using System.Text.RegularExpressions;
using Utils.Commands;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Random changes of a package, made in the same way as editors and commands make them. Every undo and redo must return exactly the same package.
/// </summary>
[TestFixture]
internal sealed class UndoSequenceTests
{
    private const int ChangeCount = 50;

    private readonly List<string> _log = [];
    private PackageLab _lab = null!;
    private Random _random = null!;
    private QDocument _document = null!;

    /// <summary>
    /// Fills or removes an empty item added by the previous change, as the user does.
    /// </summary>
    private Action? _continuation;

    [SetUp]
    public void Setup() => _lab = new PackageLab();

    [TearDown]
    public void TearDown() => _lab.Dispose();

    [Test]
    public void EveryStep_IsUndoneAndRedone([Range(1, 40)] int seed) => UiLoop.Run(() =>
    {
        _random = new Random(seed);
        _log.Clear();
        _continuation = null;
        _document = _lab.Open(_lab.CreatePackage($"{seed}.siq", ("a.png", 1)));
        var manager = _document.OperationsManager;

        // Package for every number of steps in the history
        var states = new List<string> { GetXml() };

        for (var i = 0; i < ChangeCount; i++)
        {
            var command = _random.Next(8) switch { 0 => manager.Undo, 1 => manager.Redo, _ => null };

            if (command != null)
            {
                Execute(command);
                continue;
            }

            var count = manager.UndoCount;

            if (_random.Next(5) == 0)
            {
                _log.Add("group:");
                manager.RecordComplexChange(() => Array.ForEach(new int[_random.Next(1, 4)], _ => Change()));
            }
            else
            {
                Change();
            }

            var state = GetXml();

            if (manager.UndoCount == count && state == states[count])
            {
                continue; // Nothing has been changed
            }

            // A filled stub belongs to the step which has added it, and a stub left empty cancels this step
            Assert.That(manager.UndoCount, Is.InRange(count - 1, count + 1), GetLog);
            states.RemoveRange(manager.UndoCount, states.Count - manager.UndoCount);
            states.Add(state);
        }

        foreach (var command in new[] { manager.Redo, manager.Undo, manager.Redo, manager.Undo })
        {
            while (command.CanBeExecuted)
            {
                Execute(command);
            }
        }

        Assert.That(manager.UndoCount, Is.Zero);
        Assert.That(_lab.Reports, Is.Empty, GetLog);
        return Task.CompletedTask;

        void Execute(SimpleCommand command)
        {
            if (command.CanBeExecuted)
            {
                _log.Add(command == manager.Undo ? "undo" : "redo");
                _continuation = null;
                command.Execute(null);
                Assert.That(GetXml(), Is.EqualTo(states[manager.UndoCount]), GetLog);
            }
        }
    });

    private string GetLog() => string.Join("; ", _log);

    private string GetXml()
    {
        using var stream = new MemoryStream();
        _document.Document.SaveXml(stream);
        return Regex.Replace(Encoding.UTF8.GetString(stream.ToArray()), "<files>.*?</files>", "", RegexOptions.Singleline); // Is updated by saving
    }

    private T? Pick<T>(IList<T>? list) => list?.Count > 0 ? list[_random.Next(list.Count)] : default;

    private void Change()
    {
        if (_continuation is { } continuation && _random.Next(3) > 0)
        {
            _continuation = null;
            continuation();
            return;
        }

        _continuation = null;
        var round = Pick(_document.Package.Rounds);
        var theme = Pick(round?.Themes);

        if (Pick(theme?.Questions) is not { } question)
        {
            _log.Add("new question");
            (theme ?? round?.Themes.FirstOrDefault())?.AddQuestion.Execute(null);
            return;
        }

        var info = question.Info;
        var content = question.Parameters.Select(parameter => parameter.Value.ContentValue).FirstOrDefault(value => value != null);

        (string Name, Action Execute)[] changes =
        [
            ("authors", () => ChangeList(info.Authors)),
            ("sources", () => ChangeList(theme!.Info.Sources)),
            ("right", () => ChangeList(question.Right, 1)),
            ("wrong", () => ChangeList(question.Wrong)),
            ("add author", () => AddStub(question.AddAuthors, info.Authors)),
            ("add wrong", () => AddStub(question.AddWrongAnswers, question.Wrong)),
            ("comment", () => AddComment(question.AddComments, text => info.Comments.Text = text)),
            ("showman comment", () => AddComment(question.AddShowmanComments, text => info.ShowmanComments.Text = text)),
            ("complex answer", () => (question.Parameters.HasComplexAnswer ? question.RemoveComplexAnswer : question.AddComplexAnswer).Execute(null)),
            ("question type", () => question.TypeName = Pick([QuestionTypes.Secret, QuestionTypes.Stake, QuestionTypes.Simple, QuestionTypes.NoRisk])!),
            ("answer type", () => question.SetAnswerType.Execute(Pick(
                [StepParameterValues.SetAnswerTypeType_Select, StepParameterValues.SetAnswerTypeType_Number, StepParameterValues.SetAnswerTypeType_Text]))),
            ("empty", () => question.SwitchEmpty.Execute(null)),
            ("price", () => question.Model.Price = _random.Next(5) * 100),
            ("text", () => content?.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Text, Value = _random.Next(9).ToString() }))),
            ("clone", () => question.Clone.Execute(null)),
            ("remove", () => question.Remove!.Execute(null)),
            ("theme", () => Pick([theme!.Clone, theme.ShuffleQuestions, theme.SortQuestions, round!.AddTheme, round.Clone])!.Execute(null)),
        ];

        var (name, execute) = Pick(changes);
        _log.Add(name);
        execute();
    }

    private void ChangeList(ItemsViewModel<string> list, int minCount = 0)
    {
        var index = _random.Next(list.Count + 1);

        switch (_random.Next(3))
        {
            case 0:
                list.Insert(index, "");
                Fill(list, index);
                break;

            case 1 when index < list.Count:
                list[index] = _random.Next(9).ToString();
                break;

            case 2 when index < list.Count && list.Count > minCount:
                list.RemoveAt(index);
                break;
        }
    }

    private void AddStub(System.Windows.Input.ICommand command, ItemsViewModel<string> list)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
            Fill(list, list.Count - 1);
        }
    }

    private void Fill(ItemsViewModel<string> list, int index) => _continuation = () =>
    {
        switch (_random.Next(3))
        {
            case 0:
                _log.Add("fill");
                list[index] = "Текст";
                break;

            case 1:
                _log.Add("paste");
                _document.OperationsManager.RecordComplexChange(() =>
                {
                    list[index] = "1";
                    list.Insert(index + 1, "2");
                });
                break;

            default:
                _log.Add("leave empty");
                list.RemoveAt(index);
                break;
        }
    };

    private void AddComment(System.Windows.Input.ICommand command, Action<string> write)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
            _continuation = () => write(_random.Next(2) == 0 ? "" : "Текст");
        }
        else
        {
            write(_random.Next(3) == 0 ? "" : _random.Next(9).ToString());
        }
    }
}
