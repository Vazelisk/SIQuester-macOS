using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Editors disappear while the user is typing: another node is shown, the view is switched, the question is deleted.
/// The typed text must be written, and nothing must fail.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class UnfinishedTextTests
{
    /// <summary>
    /// Checks one question of every kind. All questions of the demo package take a minute, so they are checked only on demand.
    /// </summary>
    [AvaloniaTest]
    public async Task EveryField_CanDisappear_WhileUserIsTyping([Values] Reason reason)
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel);
        var isFull = Environment.GetEnvironmentVariable("SIQ_ALL_FIELDS") == "1";
        var fieldCount = 0;

        var questions = host.Package.Rounds
            .SelectMany(round => round.Themes)
            .SelectMany(theme => theme.Questions)
            .DistinctBy(question => isFull ? question : (object)(question.TypeName, string.Join(' ', question.Parameters?.Select(parameter => parameter.Key) ?? [])))
            .ToArray();

        foreach (var question in questions)
        {
            for (var index = 0; ; index++)
            {
                await host.SelectAsync(question);

                // Authors, sources and comments are the same in all questions
                var fields = host.Panel
                    .GetVisualDescendants()
                    .OfType<TextBox>()
                    .Where(box => box is { IsReadOnly: false, IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
                    .Where(box => isFull || question == questions[0] || box.FindAncestor<InfoView>() == null)
                    .ToArray();

                if (index >= fields.Length)
                {
                    break;
                }

                fieldCount++;
                var place = $"{question.Model.Price} {question.TypeName}, field {index} of {fields.Length}: {fields[index].Text}";
                fields[index].Focus();
                fields[index].SelectAll();
                fields[index].SelectedText = "7";
                var before = host.Document.OperationsManager.Undo.CanBeExecuted;

                try
                {
                    await DisappearAsync(host, question, reason);
                }
                catch (Exception exc)
                {
                    Assert.Fail($"{place}: {exc}");
                }

                Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, place);

                while (host.Document.OperationsManager.Undo.CanBeExecuted)
                {
                    host.Undo();
                }

                await host.LayoutAsync(1);
            }
        }

        Assert.That(fieldCount, Is.GreaterThan(isFull ? 200 : 30), $"{questions.Length} questions");
    }

    private static async Task DisappearAsync(FlatHost host, QuestionViewModel question, Reason reason)
    {
        switch (reason)
        {
            case Reason.OtherNode:
                host.Document.ActiveNode = question.OwnerTheme;
                break;

            case Reason.OtherView:
                AppSettings.Default.View = ViewMode.TreeFull;
                await host.LayoutAsync(1);
                AppSettings.Default.View = ViewMode.Flat;
                break;

            case Reason.Deleted:
                question.Remove!.Execute(null);
                break;

            case Reason.PanelIsClosed:
                AppSettings.Default.Edit = EditMode.None;
                await host.LayoutAsync(1);
                AppSettings.Default.Edit = EditMode.FixedPanel;
                break;
        }

        await host.LayoutAsync(1);
    }

    public enum Reason
    {
        OtherNode,
        OtherView,
        Deleted,
        PanelIsClosed,
    }
}
