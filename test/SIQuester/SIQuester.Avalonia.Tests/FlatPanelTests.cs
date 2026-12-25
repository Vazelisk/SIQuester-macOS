using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Editing of all question and answer types in the panel of the tiles view.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatPanelTests
{
    [AvaloniaTest]
    public async Task Values_AreWritten_AndUndone()
    {
        using var host = await StartWithPanelAsync();
        var before = host.GetXml();

        async Task type(QuestionViewModel question, string oldText, string newText, Func<string?> getValue)
        {
            await host.SelectAsync(question);
            var box = host.Panel.GetVisualDescendants().OfType<TextBox>().First(item => item.IsEffectivelyVisible && item.Text == oldText);
            box.BringIntoView();
            await host.LayoutAsync();
            await host.ClickAsync(box);
            await host.PressAsync(Key.A, RawInputModifiers.Control);
            await host.TypeAsync(newText);

            // A click on another tile writes the text to the right question
            await host.ClickAsync(host.Package.Rounds[1].Themes[2]);
            Assert.That(getValue(), Is.EqualTo(newText));
            host.Undo();
            await host.LayoutAsync();
            Assert.That(host.GetXml(), Is.EqualTo(before), $"{oldText}: one undo step must restore everything");

            await host.SelectAsync(question);
            Assert.That(host.Panel.GetVisualDescendants().OfType<TextBox>().Select(item => item.Text), Does.Contain(oldText), "The field shows the restored value");
        }

        string? parameter(QuestionViewModel question, string name) => question.Model.Parameters.TryGetValue(name, out var value) ? value.SimpleValue : null;

        var text = host.Question(0, 0, 0);
        await type(text, "Это текст вопроса", "Новый текст", () => text.Model.GetText());
        await type(text, "А это правильный ответ", "Новый ответ", () => text.Right[0]);
        await type(text, "Это комментарий к вопросу. Он будет показан на экране по окончании вопроса", "Новый комментарий", () => text.Info.Comments.Text);

        var stake = host.Question(0, 0, 1);
        await type(stake, "Неправильная версия для незачёта/для бота", "Другая версия", () => stake.Wrong[0]);

        var secret = host.Question(0, 0, 2);
        await type(secret, "Новая тема", "Другая тема", () => parameter(secret, QuestionParameterNames.Theme));
        await type(secret, "2000", "2500", () => secret.Model.Parameters[QuestionParameterNames.Price].NumberSetValue?.Minimum.ToString());

        var options = host.Question(0, 2, 0);
        await type(options, "Вариант 2", "Второй", () => options.AnswerOptions!.GroupValue![1].Value.ContentValue![0].Model.Value);

        var number = host.Question(0, 2, 1);
        await type(number, "100", "-7", () => number.Right[0]);
        await type(number, "5", "10", () => parameter(number, QuestionParameterNames.AnswerDeviation));

        var time = host.Question(0, 2, 3);
        await type(time, "15", "25", () => time.AnswerDuration?.ToString());

        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Types_AreChanged_AndUndone()
    {
        using var host = await StartWithPanelAsync();
        var question = host.Question(0, 1, 0);
        var before = host.GetXml();
        await host.SelectAsync(question);

        // Every type has its own set of fields
        foreach (var type in new[] { QuestionTypes.Stake, QuestionTypes.Secret, QuestionTypes.SecretPublicPrice, QuestionTypes.SecretNoQuestion, QuestionTypes.NoRisk, QuestionTypes.ForAll, QuestionTypes.StakeAll })
        {
            Find<OptionPicker>(host.Panel).SelectedItem = Find<OptionPicker>(host.Panel).Items.OfType<OptionItem>().Single(item => item.Key == type);
            await host.LayoutAsync();
            Assert.That(question.TypeName, Is.EqualTo(type));
            Assert.That(host.Panel.GetVisualDescendants().OfType<TextBlock>().Any(text => text is { Text: "Режим передачи", IsEffectivelyVisible: true }), Is.EqualTo(type.StartsWith("secret", StringComparison.Ordinal)));
            host.Undo();
            await host.LayoutAsync();
            Assert.That(host.GetXml(), Is.EqualTo(before), type);
        }

        foreach (var type in new[] { StepParameterValues.SetAnswerTypeType_Select, StepParameterValues.SetAnswerTypeType_Number, StepParameterValues.SetAnswerTypeType_Point, StepParameterValues.SetAnswerTypeType_ManagedByClient })
        {
            question.SetAnswerType.Execute(type);
            await host.LayoutAsync();
            Assert.That(question.Parameters.AnswerType, Is.EqualTo(type));
            Assert.That(Find<AnswersView>(host.Panel).IsEffectivelyVisible);
            host.Undo();
            await host.LayoutAsync();
            Assert.That(host.GetXml(), Is.EqualTo(before), type);
            Assert.That(Find<AnswersView>(host.Panel).FindDescendant<TextBox>()?.Text, Is.EqualTo("А это обычный ответ"), "The text answer is shown again");
        }

        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task ScrollPosition_IsKept_ForQuestions()
    {
        using var host = await StartWithPanelAsync();
        await host.SelectAsync(host.Question(0, 0, 2));
        var viewport = host.Panel.FindDescendant<ScrollViewer>()!;
        Assert.That(viewport.Extent.Height, Is.GreaterThan(viewport.Viewport.Height), "The question must be higher than the panel");
        viewport.Offset = new Vector(0, 80);

        // The same part of the next question is shown: answers can be reviewed without scrolling every time
        await host.SelectAsync(host.Question(0, 0, 3));
        Assert.That(viewport.Offset.Y, Is.EqualTo(80).Within(1));

        await host.ClickAsync(host.Package.Rounds[0].Themes[0]);
        Assert.That(viewport.Offset.Y, Is.Zero, "Another set of fields is shown from its beginning");
    }
}
