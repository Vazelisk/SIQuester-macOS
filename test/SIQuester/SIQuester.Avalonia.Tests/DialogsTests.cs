using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Modal dialogs: package tags and export options.
/// </summary>
internal sealed class DialogsTests
{
    /// <summary>
    /// Formats passed by the shared view model.
    /// </summary>
    private static readonly Dictionary<string, string> Formats = new()
    {
        ["Текстовые файлы"] = "txt",
        ["Файлы HTML"] = "html",
        ["Документы DOCX"] = "docx",
        ["Документы RTF"] = "rtf",
        ["Документы XPS"] = "xps"
    };

    private static async Task<(Task<ExportOptions?> task, ExportOptionsDialog dialog)> OpenOptionsAsync(AppHost host)
    {
        var task = ExportOptionsDialog.ShowAsync(host.Window, "Экспорт", Formats);
        await host.LayoutAsync();
        return (task, host.Window.OwnedWindows.OfType<ExportOptionsDialog>().Single());
    }

    [AvaloniaTest]
    public async Task ExportOptions_ReturnFormat_AndEncoding()
    {
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);

        var (task, dialog) = await OpenOptionsAsync(host);
        var formats = dialog.FindDescendant<ListBox>()!;
        var encodings = dialog.FindDescendant<ComboBox>()!;

        Assert.That(formats.Items, Is.EqualTo(new[] { "Текстовые файлы (*.txt)", "Файлы HTML (*.html)", "Документы DOCX (*.docx)", "Документы RTF (*.rtf)", "Документы PDF (*.pdf)" }));
        Assert.That(encodings.SelectedItem, Is.EqualTo("UTF-8"));

        encodings.SelectedIndex = 1;
        await user.ClickAsync("Открыть файл после сохранения");
        await host.ScreenshotAsync("export-options", dialog);
        await user.ClickAsync("Далее…");

        var result = await task;
        Assert.That((result!.FormatIndex, result.Extension, result.OpenAfterSaving), Is.EqualTo((0, "txt", true)));
        Assert.That(result.Encoding.CodePage, Is.EqualTo(1251));

        // The last choice is remembered. PDF is used instead of XPS under the same number
        (task, dialog) = await OpenOptionsAsync(host);
        encodings = dialog.FindDescendant<ComboBox>()!;
        Assert.That(encodings.SelectedIndex, Is.EqualTo(1));

        for (var i = 0; i < 4; i++)
        {
            await user.PressAsync(Key.Down);
        }

        Assert.That(encodings.IsEffectivelyEnabled, Is.False, "Only text files have an encoding");
        encodings.SelectedIndex = 0;
        dialog.FindDescendant<CheckBox>()!.IsChecked = false;
        await user.PressAsync(Key.Enter);

        result = await task;
        Assert.That((result!.FormatIndex, result.FormatName, result.Extension, result.OpenAfterSaving), Is.EqualTo((4, "Документы PDF", "pdf", false)));
    }

    [AvaloniaTest]
    public async Task ExportOptions_CanBeCancelled([Values(Key.Escape, Key.W)] Key key)
    {
        using var host = await AppHost.StartAsync();
        var (task, _) = await OpenOptionsAsync(host);
        await new TestUser(host).PressAsync(key, command: key == Key.W);
        Assert.That(await task, Is.Null);
    }

    private static async Task<(Task<IEnumerable<string>?> task, SelectTagsDialog dialog)> OpenTagsAsync(AppHost host)
    {
        var task = SelectTagsDialog.ShowAsync(host.Window, new SelectTagsViewModel(host.Document.Package.Tags));
        await host.LayoutAsync();
        return (task, host.Window.OwnedWindows.OfType<SelectTagsDialog>().Single());
    }

    private static string[] GetSelectedTags(SelectTagsDialog dialog) =>
        [.. dialog.FindDescendant<WrapPanel>()!.Children.OfType<Border>().Select(border => border.FindDescendant<TextBlock>()!.Text!)];

    [AvaloniaTest]
    public async Task Tags_AreTyped_Selected_AndRemoved()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var user = new TestUser(host);
        var (task, dialog) = await OpenTagsAsync(host);
        var input = dialog.FindDescendant<TextBox>()!;

        Assert.That(GetSelectedTags(dialog), Is.EqualTo(new[] { "Тест" }));
        Assert.That(input.IsFocused, Is.True);

        // Several tags, repeated ones are skipped
        await user.TypeAsync("Фильмы, Тест , Кадры,");
        await user.PressAsync(Key.Enter);
        Assert.That(GetSelectedTags(dialog), Is.EqualTo(new[] { "Тест", "Фильмы", "Кадры" }));
        Assert.That(input.Text, Is.Empty);

        // Known tags are switched on and off
        await user.ClickAsync("Аниме");
        await user.ClickAsync("История");
        await host.LayoutAsync(600); // Otherwise it would be a double click
        await user.ClickAsync(dialog.FindDescendant<ToggleButton>(button => Equals(button.Tag, "История"))!);
        Assert.That(GetSelectedTags(dialog), Is.EqualTo(new[] { "Тест", "Фильмы", "Кадры", "Аниме" }));
        Assert.That(dialog.FindDescendant<ToggleButton>(button => Equals(button.Tag, "Аниме"))!.IsChecked, Is.True);

        await user.ClickAsync("Удалить");
        Assert.That(GetSelectedTags(dialog), Is.EqualTo(new[] { "Фильмы", "Кадры", "Аниме" }));

        await host.ScreenshotAsync("tags", dialog);
        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.ScreenshotAsync("tags-dark", dialog);
        AppSettings.Default.Theme = ThemeOption.Light;

        // Enter in the empty field accepts the dialog
        input.Focus();
        await user.PressAsync(Key.Enter);
        Assert.That(await task, Is.EqualTo(new[] { "Фильмы", "Кадры", "Аниме" }));
        Assert.That(host.Document.Package.Tags, Is.EqualTo(new[] { "Тест" }), "The package is changed by the caller only");
    }

    [AvaloniaTest]
    public async Task Tags_DoubleClickAccepts_AndEscapeCancels()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var user = new TestUser(host);
        var (task, dialog) = await OpenTagsAsync(host);

        await user.TypeAsync("не добавленный");
        var known = dialog.FindDescendant<ToggleButton>(button => Equals(button.Tag, "Аниме"))!;
        var point = user.GetPoint(known);
        await user.ClickAsync(point);
        await user.ClickAsync(point);
        Assert.That(await task, Is.EqualTo(new[] { "Тест", "Аниме", "не добавленный" }), "The typed text is not lost");

        (task, _) = await OpenTagsAsync(host);
        await user.TypeAsync("лишний");
        await user.PressAsync(Key.Escape);
        Assert.That(await task, Is.Null);
    }
}
