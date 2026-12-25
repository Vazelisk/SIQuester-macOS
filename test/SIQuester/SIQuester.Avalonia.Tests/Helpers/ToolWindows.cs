using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Replace;
using SIQuester.Mac.Tools.Validation;
using SIQuester.ViewModel;
using SkiaSharp;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Defines windows of package tools.
/// </summary>
public enum ToolKind
{
    BulkEdit,
    Validation,
    Replace,
    MediaOptimizer
}

/// <summary>
/// Opens windows of package tools.
/// </summary>
internal static class ToolWindows
{
    public static async Task<ToolWindow> OpenAsync(AppHost host, ToolKind kind)
    {
        Action<QDocument> open = kind switch
        {
            ToolKind.BulkEdit => PackageTools.OpenBulkEdit,
            ToolKind.Validation => PackageTools.OpenValidation,
            ToolKind.Replace => PackageTools.OpenReplace,
            _ => PackageTools.OpenMediaOptimizer
        };

        open(host.Document);
        var window = host.Window.OwnedWindows.OfType<ToolWindow>().Single();
        await WaitAsync(host, window);
        return window;
    }

    /// <summary>
    /// Waits until the window shows actual results.
    /// </summary>
    public static async Task WaitAsync(AppHost host, ToolWindow window)
    {
        switch (window.DataContext)
        {
            case BulkEditViewModel viewModel:
                await viewModel.WaitPreviewAsync();
                break;

            case ValidationViewModel viewModel:
                await viewModel.WaitAsync();
                break;

            case ReplaceViewModel viewModel:
                await viewModel.WaitAsync();
                break;

            case MediaOptimizerViewModel viewModel:
                await viewModel.WaitAsync();
                break;
        }

        await host.LayoutAsync();
    }

    /// <summary>
    /// Creates a package whose names, texts and files are much longer than columns of tables. Many of its questions have problems.
    /// </summary>
    public static async Task<string> CreateLongPackageAsync()
    {
        const string longText = "очень длинный текст, который не помещается ни в одну строку даже самого широкого окна программы";
        var path = Path.Combine(TestEnvironment.CreateFolder(), $"Пакет, {longText}.siq");

        using var document = SIDocument.Create($"Пакет, {longText}", "", File.Create(path));

        for (var r = 1; r <= 2; r++)
        {
            var round = new Round { Name = $"{r}-й раунд, {longText}" };

            for (var t = 1; t <= 3; t++)
            {
                var theme = new Theme { Name = $"Тема {t}, {longText}" };

                for (var q = 1; q <= 4; q++)
                {
                    var fileName = $"{r}{t}{q} {longText}.png";
                    var question = TestPackages.CreateQuestion(1000 * q, $"Вопрос {r}{t}{q} (скобка не закрыта, {longText}", $"Ответ {r}{t}{q}, {longText}");
                    question.Info.Sources.Add($"https://site.ru/{r}{t}{q}/{longText.Replace(' ', '-')}");

                    question.Parameters[QuestionParameterNames.Question].ContentValue!.Add(new ContentItem
                    {
                        Type = ContentTypes.Image,
                        IsRef = true,
                        Value = fileName,
                        Placement = q == 1 ? ContentPlacements.Background : ContentPlacements.Screen
                    });

                    await AddImageAsync(document, fileName, q == 4 ? 1 : r * 100 + t * 10 + q);
                    theme.Questions.Add(question);
                }

                round.Themes.Add(theme);
            }

            document.Package.Rounds.Add(round);
        }

        await AddImageAsync(document, $"лишний файл, {longText}.png", 2);
        document.Save();
        return path;
    }

    private static Task AddImageAsync(SIDocument document, string name, int seed) =>
        document.Images.AddFileAsync(name, new MemoryStream(TestImages.Create(400, 300, SKEncodedImageFormat.Png, seed: seed)));
}
