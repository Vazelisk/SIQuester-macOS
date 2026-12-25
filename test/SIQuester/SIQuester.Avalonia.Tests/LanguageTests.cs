using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The whole interface must be in Russian: opens all pages, tools and menus and looks for English texts.
/// </summary>
internal sealed partial class LanguageTests
{
    /// <summary>
    /// Names and formats which are the same in all languages.
    /// </summary>
    private static readonly string[] CommonWords =
    [
        "SIGameTestNew", "SIQuester", "SIGame", "macOS", "Finder", "Excel", "Numbers", "Google", "HTML", "YAML", "Esc", "SIStorage", "Avalonia", "Steam", "Windows", "Inter", "OpenAI",
        "https", "http", "GitHub", "Telegram", "Safari", "Unicode", "ffmpeg", "JPEG", "WebP", "Mac"
    ];

    private readonly SortedSet<string> _texts = new(StringComparer.Ordinal);

    [AvaloniaTest]
    public async Task Interface_IsInRussian()
    {
        using var host = await AppHost.StartAsync();
        await CollectAsync(host);
        host.Main.New.Execute(null);
        await CollectAsync(host);
        host.Main.SetSettings.Execute(null);
        await CollectAsync(host);
        host.Main.SearchFolder.Execute(null);
        await CollectAsync(host);
        host.Main.ImportTxt.Execute(null);
        await CollectAsync(host);
        PackageWizards.OpenMediaFolderWizard();
        await CollectAsync(host);
        PackageWizards.OpenTableImport();
        await CollectAsync(host);

        host.Main.Open.Execute(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        var document = host.Document;

        foreach (var view in new[] { ViewMode.TreeFull, ViewMode.Flat })
        {
            AppSettings.Default.View = view;
            var question = document.Package.Rounds[0].Themes[0].Questions[1];
            document.Navigate.Execute(question);
            await host.LayoutAsync(700);
            question.IsExpanded = true;
            await CollectAsync(host);
        }

        document.IsSideOpened = true;

        for (var i = 0; i < 7; i++)
        {
            document.SideIndex = i;
            await CollectAsync(host);
        }

        foreach (var open in new Action<QDocument>[] { PackageTools.OpenBulkEdit, PackageTools.OpenMediaOptimizer, PackageTools.OpenValidation, PackageTools.OpenReplace })
        {
            Dispatcher.UIThread.Post(() => open(document));
            await host.LayoutAsync(1200);
            var window = new TestUser(host).Window;
            Assert.That(window, Is.Not.SameAs(host.Window), "The tool is not opened");
            Collect(window);
            window.Close();
            await host.LayoutAsync();
        }

        document.ExportDinabank.Execute(null);
        await CollectAsync(host);
        document.Dialog = null;
        document.SelectThemes.Execute(null);
        await CollectAsync(host);
        document.Dialog = null;

        Assert.That(_texts, Has.Count.GreaterThan(400));
        var packageTexts = GetPackageTexts(document);
        Assert.That(_texts.Where(IsEnglish), Is.Empty);
        Assert.That(_texts.Where(text => text.Contains("Ctrl") || text.Contains("Insert")), Is.Empty, "There are no such keys on a Mac keyboard");

        bool IsEnglish(string text) =>
            !RussianRegex().IsMatch(text) && !FileNameRegex().IsMatch(text) && !packageTexts.Any(text.Contains)
            && EnglishRegex().IsMatch(CommonWords.Aggregate(text, (current, word) => current.Replace(word, "", StringComparison.Ordinal)));

    }

    private async Task CollectAsync(AppHost host)
    {
        await host.LayoutAsync(400);
        Collect(host.Window);
    }

    private void Collect(Window window)
    {
        foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
        {
            Add(ToolTip.GetTip(control) as string);

            switch (control)
            {
                case TextBlock block:
                    Add(block.Text);
                    break;

                case TextBox box:
                    Add(box.PlaceholderText);
                    break;
            }

            if (control is Button { Flyout: PopupFlyoutBase flyout } && flyout is MenuFlyout menu)
            {
                AddItems(menu.Items);
            }

            if (control.ContextMenu is { } contextMenu)
            {
                AddItems(contextMenu.Items);
            }
        }
    }

    private void AddItems(IEnumerable<object?> items)
    {
        foreach (var item in items.OfType<MenuItem>())
        {
            Add(item.Header as string);
            AddItems(item.Items);
        }
    }

    private void Add(string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            _texts.Add(text.Trim());
        }
    }

    /// <summary>
    /// Gets texts which belong to the opened package. The longest ones are the first.
    /// </summary>
    private static string[] GetPackageTexts(QDocument document)
    {
        using var stream = new MemoryStream();
        document.Document.SaveXml(stream);
        stream.Position = 0;
        var xml = System.Xml.Linq.XDocument.Load(stream);

        return
        [
            .. xml.Descendants()
                .SelectMany(element => element.Attributes().Select(attribute => attribute.Value).Append(element.Value))
                .Select(value => value.Trim())
                .Where(value => value.Length > 3)
                .Distinct()
                .OrderByDescending(value => value.Length)
        ];
    }

    [GeneratedRegex("[A-Za-z]{4,}")]
    private static partial Regex EnglishRegex();

    [GeneratedRegex("[А-Яа-яЁё]{3,}")]
    private static partial Regex RussianRegex();

    [GeneratedRegex(@"\.(siq|jpg|png)\b")]
    private static partial Regex FileNameRegex();
}
