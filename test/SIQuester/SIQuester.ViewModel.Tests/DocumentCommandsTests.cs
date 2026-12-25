using Microsoft.Extensions.DependencyInjection;
using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Tests.Helpers;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks commands which change the whole document.
/// </summary>
[TestFixture]
internal sealed class DocumentCommandsTests
{
    private IServiceProvider _serviceProvider = null!;
    private QDocument _document = null!;

    [SetUp]
    public void Setup()
    {
        IsolatedTempFolder.EnsureIsolated();
        _serviceProvider = TestHelper.CreateServiceProvider();

        var document = SIDocument.Create("Package", "Author");
        document.Package.CreateRound(RoundTypes.Standart, "Round").CreateTheme("Тема \"раз\"").CreateQuestion(100).Right[0] = "\"Ответ\"";
        _document = _serviceProvider.GetRequiredService<IDocumentViewModelFactory>().CreateViewModelFor(document, "Package");
    }

    [TearDown]
    public void TearDown()
    {
        _document.Dispose();
        (_serviceProvider as IDisposable)?.Dispose();
    }

    private string GetXml()
    {
        using var stream = new MemoryStream();
        _document.Document.SaveXml(stream);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    [Test]
    public void Wikify_IsOneUndoStep()
    {
        var original = GetXml();
        _document.Wikify.Execute(null);

        var theme = _document.Package.Rounds[0].Themes[0];

        Assert.Multiple(() =>
        {
            Assert.That(theme.Model.Name, Is.EqualTo("Тема «раз»"));
            Assert.That(theme.Questions[0].Right[0], Is.EqualTo("«Ответ»"));
            Assert.That(theme.Questions[0].Model.Right[0], Is.EqualTo("«Ответ»"));
        });

        _document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(), Is.EqualTo(original));
        Assert.That(_document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [Test]
    public void MovedItems_KeepTheirOrder_InTheModel()
    {
        var round = _document.Package.Rounds[0];

        for (var i = 2; i < 5; i++)
        {
            round.Themes.Add(new ThemeViewModel(new Theme { Name = i.ToString() }));
        }

        string[] getNames() => [.. round.Model.Themes.Select(theme => theme.Name)];

        round.Themes.Move(0, 2);
        Assert.That(getNames(), Is.EqualTo(new[] { "2", "3", "Тема \"раз\"", "4" }));

        round.Themes.Move(3, 0);
        Assert.That(getNames(), Is.EqualTo(new[] { "4", "2", "3", "Тема \"раз\"" }));

        _document.OperationsManager.Undo.Execute(null);
        _document.OperationsManager.Undo.Execute(null);
        Assert.That(getNames(), Is.EqualTo(new[] { "Тема \"раз\"", "2", "3", "4" }));
        Assert.That(round.Themes.Select(theme => theme.Model.Name), Is.EqualTo(getNames()));

        _document.OperationsManager.Redo.Execute(null);
        Assert.That(getNames(), Is.EqualTo(new[] { "2", "3", "Тема \"раз\"", "4" }));
    }

    [Test]
    public void DialogErrors_AreReported()
    {
        var errors = new List<Exception>();
        _document.Error += (exc, _) => errors.Add(exc);

        var dialog = new SelectThemesViewModel(_document, _serviceProvider.GetRequiredService<IDocumentViewModelFactory>());
        _document.Dialog = dialog;
        dialog.OnError(new InvalidOperationException("Test"));
        Assert.That(errors, Has.Count.EqualTo(1));

        _document.Dialog = null;
        dialog.OnError(new InvalidOperationException("Test"));
        Assert.That(errors, Has.Count.EqualTo(1), "A closed dialog must be forgotten");
    }
}
