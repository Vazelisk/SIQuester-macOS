using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Styles;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Mac.Views.Workspaces.Settings;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Settings page.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SettingsViewTests
{
    private static AppSettings Settings => AppSettings.Default;

    private static async Task<SettingsView> OpenAsync(AppHost host)
    {
        host.Main.SetSettings.Execute(null);
        return await host.WaitForPageAsync<SettingsView>();
    }

    private static void Select(OptionPicker picker, string title)
    {
        picker.SelectedItem = picker.ItemsSource!.Cast<OptionItem>().Single(item => item.Title == title);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTest]
    public async Task ThemeAndFont_AreAppliedAtOnce()
    {
        using var host = await AppHost.StartAsync();
        var view = await OpenAsync(host);

        Select(view.Get<OptionPicker>("themeBox"), "Тёмная");
        Assert.That(host.Window.ActualThemeVariant, Is.EqualTo(ThemeVariant.Dark));

        Select(view.Get<OptionPicker>("themeBox"), "Тёмно-серая");
        Assert.That(Settings.Theme, Is.EqualTo(ThemeOption.DarkGray));
        Assert.That(host.Window.ActualThemeVariant, Is.EqualTo(ThemeManager.DarkGray));

        var example = view.Get<TextBlock>("fontExample");
        host.Type(view.Get<NumberBox>("fontSizeBox"), "24");
        host.Press(Key.Enter);
        Assert.That(example.FontSize, Is.EqualTo(24));

        var fonts = view.Get<OptionPicker>("fontBox");
        Assert.That(fonts.Value, Is.EqualTo("Inter"));
        var font = fonts.ItemsSource!.Cast<OptionItem>().First(item => item.Key != "Inter").Key;
        Select(fonts, font);
        Assert.That(example.FontFamily, Is.EqualTo(new FontFamily($"{font}, fonts:Inter#Inter")));
    }

    [AvaloniaTest]
    public async Task Changes_SurviveRestart()
    {
        using (var host = await AppHost.StartAsync())
        {
            Settings.AutomaticTextImport = false;
            var view = await OpenAsync(host);

            foreach (var box in view.Get<ScrollViewer>("root").FindDescendant<StackPanel>(panel => panel.Classes.Contains("options"))!.Children.OfType<CheckBox>())
            {
                box.IsChecked = !box.IsChecked;
            }

            view.Get<CheckBox>("autoSaveBox").IsChecked = false;
            view.Get<CheckBox>("imageDurationBox").IsChecked = true;
            host.Type(view.Get<NumberBox>("imageSecondsBox"), "7");
            host.Type(view.Get<NumberBox>("optionCountBox"), "1");
            host.Press(Key.Enter);
            Assert.That(Settings.SelectOptionCount, Is.EqualTo(2), "At least two options are required");
            host.Type(view.Get<NumberBox>("optionCountBox"), "6");
            host.Type(view.Get<NumberBox>("questionBaseBox"), "50");
            Select(view.Get<OptionPicker>("flatLayoutBox"), "Список");
            Select(view.Get<OptionPicker>("languageBox"), "English");
            Select(view.Get<OptionPicker>("themeBox"), "Тёмная");

            view.Get<CheckBox>("gptBox").IsChecked = true;
            Select(view.Get<OptionPicker>("gptModelBox"), "gpt-4o-2024-08-06");
            Assert.That(view.Get<TextBox>("gptKeyBox").PasswordChar, Is.Not.EqualTo(default(char)), "The key must not be shown");
            host.Type(view.Get<TextBox>("gptKeyBox"), " secret-key ");
        }

        // The application saves settings when it is closed
        var saved = SettingsStorage.Load();

        Assert.Multiple(() =>
        {
            Assert.That(saved.AutomaticTextImport, Is.True);
            Assert.That(saved.ChangePriceOnMove, Is.False);
            Assert.That(saved.CreateQuestionsWithTheme, Is.True);
            Assert.That(saved.ShowToolTips, Is.False);
            Assert.That(saved.AutoSave, Is.False);
            Assert.That(saved.AlightAnswersRight, Is.False);
            Assert.That(saved.RemoveLinks, Is.False);
            Assert.That(saved.CheckFileSize, Is.False);
            Assert.That(saved.SetRightAnswerFromFileName, Is.True);
            Assert.That(saved.AskToSetTagsOnSave, Is.True);
            Assert.That(saved.UseImageDuration, Is.True);
            Assert.That(saved.ImageDurationSeconds, Is.EqualTo(7));
            Assert.That(saved.SelectOptionCount, Is.EqualTo(6));
            Assert.That(saved.QuestionBase, Is.EqualTo(50));
            Assert.That(saved.FlatLayoutMode, Is.EqualTo(FlatLayoutMode.List));
            Assert.That(saved.Language, Is.EqualTo("en-US"));
            Assert.That(saved.Theme, Is.EqualTo(ThemeOption.Dark));
            Assert.That(saved.UseGPT, Is.True);
            Assert.That(saved.GPTModel, Is.EqualTo("gpt-4o-2024-08-06"));
            Assert.That(saved.GPTApiKey, Is.EqualTo("secret-key"));
            Assert.That(File.ReadAllText(Path.Combine(AppEnvironment.DataFolder, "usersettings.json")), Does.Not.Contain("secret-key"));
        });

        File.Delete(Path.Combine(AppEnvironment.DataFolder, "gpt.key"));
    }

    [AvaloniaTest]
    public async Task CostSetters_AreEditedAndSaved()
    {
        using (var host = await AppHost.StartAsync())
        {
            var view = await OpenAsync(host);
            var list = view.Get<ItemsControl>("costSetters");
            var rows = (IList<CostSetterRow>)list.ItemsSource!;

            Assert.That(rows.Select(row => row.Example).First(), Is.EqualTo("10, 20, 30, 40, 50"));

            list.ContainerFromIndex(1)!.FindDescendant<Button>(button => button.Classes.Contains("removeCostSetter"))!.PerformClick();
            Assert.That(Settings.CostSetters.Select(setter => setter.BaseValue), Is.EqualTo(new[] { 10, 100, 200, 300 }));

            view.Get<Button>("addCostSetterButton").PerformClick();
            await host.WaitAsync(() => list.ContainerFromIndex(4)?.IsKeyboardFocusWithin == true);
            Settings.HasChanges = false;

            // The user continues typing: the first field of the new rule is already active
            var fields = list.ContainerFromIndex(4)!;
            var baseBox = fields.FindDescendant<NumberBox>()!;
            Assert.That(baseBox.IsFocused, Is.True);
            host.Type(baseBox, "50");
            host.Press(Key.Tab);
            host.Type(fields.FindDescendant<NumberBox>(box => box.IsFocused)!, "25");
            host.Press(Key.Enter);

            Assert.That(rows[4].Example, Is.EqualTo("50, 75, 100, 125, 150"));
            Assert.That(Settings.HasChanges, Is.True, "A changed rule alone must be saved");
            await host.ScreenshotAsync("settings-prices");
        }

        Assert.That(SettingsStorage.Load().CostSetters.Select(setter => $"{setter.BaseValue}+{setter.Increment}"), Is.EqualTo(new[] { "10+10", "100+100", "200+200", "300+300", "50+25" }));
    }

    [AvaloniaTest]
    public async Task Reset_RestoresDefaults_AfterConfirmation()
    {
        using var host = await AppHost.StartAsync();
        var view = await OpenAsync(host);

        Settings.FontFamily = "Arial";
        Settings.FontSize = 30;
        Settings.Theme = ThemeOption.Dark;
        Settings.ShowToolTips = false;
        Settings.QuestionBase = 10;
        Settings.CostSetters.Clear();
        Settings.FlatScale = FlatScale.Package;
        Settings.UseGPT = true;

        host.Answer = (_, buttons) => buttons[0].Result; // "No"
        view.Get<Button>("resetButton").PerformClick();
        Assert.That(Settings.FontSize, Is.EqualTo(30));

        var isScaleChanged = false;
        Settings.PropertyChanged += (_, e) => isScaleChanged |= e.PropertyName == nameof(AppSettings.FlatScale);
        host.Answer = null;
        view.Get<Button>("resetButton").PerformClick();

        Assert.Multiple(() =>
        {
            Assert.That(Settings.FontFamily, Is.EqualTo("Inter"), "Calibri does not exist on a Mac");
            Assert.That(Settings.FontSize, Is.EqualTo(15));
            Assert.That(Settings.Theme, Is.EqualTo(ThemeOption.Light));
            Assert.That(Settings.ShowToolTips, Is.True);
            Assert.That(Settings.QuestionBase, Is.EqualTo(100));
            Assert.That(Settings.CostSetters, Has.Count.EqualTo(5));
            Assert.That(Settings.FlatScale, Is.EqualTo(FlatScale.Theme));
            Assert.That(isScaleChanged, Is.True, "Opened documents must be notified");
            Assert.That(Settings.UseGPT, Is.True, "GPT parameters are kept");
            Assert.That(view.Get<ItemsControl>("costSetters").ItemCount, Is.EqualTo(5));
            Assert.That(view.Get<NumberBox>("fontSizeBox").Text, Is.EqualTo("15"));
        });
    }

    [AvaloniaTest]
    public async Task Language_RequiresRestart()
    {
        using var host = await AppHost.StartAsync();
        var view = await OpenAsync(host);
        var notice = view.FindDescendant<Border>(border => border.Classes.Contains("notice"))!;
        Assert.That(notice.IsVisible, Is.False);

        Select(view.Get<OptionPicker>("languageBox"), "English");
        Assert.That(notice.IsVisible, Is.True);
        await host.ScreenshotAsync("settings-language");

        Select(view.Get<OptionPicker>("languageBox"), "Русский");
        Assert.That(notice.IsVisible, Is.False);
        Settings.Language = "ru-RU";
    }

    [AvaloniaTest]
    public async Task TypedNumber_IsKept_WhenTabIsClosed()
    {
        using var host = await AppHost.StartAsync();
        var view = await OpenAsync(host);

        host.Type(view.Get<NumberBox>("optionCountBox"), "5");
        Assert.That(Settings.SelectOptionCount, Is.EqualTo(4), "The number is not finished yet");

        host.Main.DocList[0].Close.Execute(null);
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Is.Empty);
        Assert.That(Settings.SelectOptionCount, Is.EqualTo(5));
    }

    [AvaloniaTest]
    public async Task UnavailableSettings_AreNotShown()
    {
        using var host = await AppHost.StartAsync();
        var view = await OpenAsync(host);

        var captions = view.Get<ScrollViewer>("root").FindDescendant<StackPanel>(panel => panel.Classes.Contains("options"))!.Children
            .OfType<CheckBox>()
            .Select(box => box.Content as string)
            .ToArray();

        Assert.That(captions, Does.Not.Contain(SIQuester.Properties.Resources.SpellChecking));
        Assert.That(captions, Does.Not.Contain(SIQuester.Properties.Resources.InstallUpdates));
    }
}
