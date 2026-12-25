using Avalonia.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Export;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.ViewModel;
using System.Windows.Input;
using Utils;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Shows dialogs of a document in the main window.
/// </summary>
/// <remarks>
/// Tests can replace <see cref="Browser.Opener" /> and <see cref="PackageExporter.TargetSelector" />: they are restored at the end.
/// </remarks>
internal sealed class DialogHost : IDisposable
{
    private readonly Action<string> _opener = Browser.Opener;
    private readonly Func<QDocument, ExportTarget?> _targetSelector = PackageExporter.TargetSelector;

    public AppHost App { get; }

    public TestUser User { get; }

    /// <summary>
    /// Document which owns the dialogs. Other documents can be opened later.
    /// </summary>
    public QDocument Document { get; }

    /// <summary>
    /// The last address or file which has been opened by the application.
    /// </summary>
    public string? OpenedAddress { get; private set; }

    private DialogHost(AppHost app)
    {
        (App, User, Document) = (app, new TestUser(app), app.Document);
        Browser.Opener = address => OpenedAddress = address;
    }

    /// <summary>
    /// Opens the package in the application.
    /// </summary>
    public static async Task<DialogHost> StartAsync(string package, int width = 1280, int height = 800) => new(await AppHost.StartAsync(package, width, height));

    /// <summary>
    /// Opens the demo package which contains questions of all types.
    /// </summary>
    public static Task<DialogHost> StartWithDemoAsync() => StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

    /// <summary>
    /// All questions in the order of the package.
    /// </summary>
    public IReadOnlyList<QuestionViewModel> Questions => [.. Document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions)];

    /// <summary>
    /// Executes the command and waits for the view of the dialog.
    /// </summary>
    public async Task<T> OpenAsync<T>(ICommand command, object? parameter = null) where T : Control
    {
        command.Execute(parameter);
        T? view = null;
        await App.WaitAsync(() => (view = TryFind<T>()) is { IsEffectivelyVisible: true } && view.Bounds.Width > 0);
        await App.LayoutAsync();
        return view!;
    }

    /// <summary>
    /// Opens the preview of the question with the provided number.
    /// </summary>
    /// <param name="number">Question number in the package starting from 1.</param>
    /// <param name="isPlaying">Play the question automatically. Otherwise steps are changed only by the test.</param>
    public async Task<QuestionPlayView> OpenPreviewAsync(int number, bool isPlaying = false)
    {
        var view = await OpenAsync<QuestionPlayView>(Document.PlayQuestion, Questions[number - 1]);

        if (!isPlaying)
        {
            view.Player!.TogglePlay();
        }

        return view;
    }

    public T? TryFind<T>(Func<T, bool>? predicate = null) where T : class => App.Window.FindDescendant(predicate);

    public T Find<T>(Func<T, bool>? predicate = null) where T : class => TryFind(predicate) ?? throw new InvalidOperationException($"{typeof(T).Name} is not found");

    public Task ScreenshotAsync(string name) => App.ScreenshotAsync(name);

    public void Dispose()
    {
        Browser.Opener = _opener;
        PackageExporter.TargetSelector = _targetSelector;
        App.Dispose();
    }
}
