using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Mac.Tools.Wizards.Views;
using System.IO.Compression;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Imitates work of the user with pages of wizards.
/// </summary>
internal static class WizardActions
{
    /// <summary>
    /// Names like in the package of films: film01_1.jpg ... film88_6.jpg.
    /// </summary>
    public static string[] GetFilmNames(int films, int frames) =>
        [.. Enumerable.Range(1, films).SelectMany(film => Enumerable.Range(1, frames).Select(frame => $"film{film:00}_{frame}.jpg"))];

    /// <summary>
    /// Unpacks pictures of the package to a new folder.
    /// </summary>
    public static async Task<string> ExtractImagesAsync(string package)
    {
        var folder = TestEnvironment.CreateFolder();
        using var archive = ZipFile.OpenRead(package);

        foreach (var entry in archive.Entries.Where(entry => entry.FullName.StartsWith("Images/")))
        {
            await entry.ExtractToFileAsync(Path.Combine(folder, entry.Name));
        }

        return folder;
    }

    public static string GetAnswers(int count) => string.Join('\n', Enumerable.Range(1, count).Select(index => $"Фильм номер {index} / Movie {index}"));

    /// <summary>
    /// Waits until the page is shown.
    /// </summary>
    public static async Task<T> GetPageAsync<T>(this AppHost host) where T : Control
    {
        await host.WaitAsync(() => host.Window.FindDescendant<T>(view => view.IsEffectivelyVisible) is { Bounds.Width: > 0 });
        await host.LayoutAsync();
        return host.Window.FindDescendant<T>(view => view.IsEffectivelyVisible)!;
    }

    public static async Task<(MediaFolderWizardViewModel ViewModel, MediaFolderWizardView View)> OpenMediaWizardAsync(this AppHost host)
    {
        PackageWizards.OpenMediaFolderWizard();
        var view = await host.GetPageAsync<MediaFolderWizardView>();
        return ((MediaFolderWizardViewModel)view.DataContext!, view);
    }

    public static async Task<(TableImportViewModel ViewModel, TableImportView View)> OpenTableWizardAsync(this AppHost host)
    {
        PackageWizards.OpenTableImport();
        var view = await host.GetPageAsync<TableImportView>();
        return ((TableImportViewModel)view.DataContext!, view);
    }

    private static Point GetCenter(this AppHost host, Visual control) => GetPoint(host, control, 0.5, 0.5);

    /// <summary>
    /// Gets a point of the control in the coordinates of the window.
    /// </summary>
    /// <param name="host">Window.</param>
    /// <param name="control">Control.</param>
    /// <param name="x">Horizontal position from 0 to 1.</param>
    /// <param name="y">Vertical position from 0 to 1.</param>
    private static Point GetPoint(AppHost host, Visual control, double x, double y) =>
        control.TranslatePoint(new Point(control.Bounds.Width * x, control.Bounds.Height * y), host.Window) ?? throw new InvalidOperationException("The control is not shown");

    /// <summary>
    /// Clicks the center of the control with the mouse.
    /// </summary>
    public static void Click(this AppHost host, Visual control)
    {
        var point = host.GetCenter(control);
        host.Window.MouseDown(point, MouseButton.Left);
        host.Window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Drags one control over another one with the mouse.
    /// </summary>
    /// <param name="host">Window.</param>
    /// <param name="source">Dragged control.</param>
    /// <param name="target">Control under the pointer at the end.</param>
    /// <param name="x">Horizontal position inside the target from 0 to 1.</param>
    /// <param name="beforeDrop">Executed when the pointer is over the target.</param>
    public static async Task DragAsync(this AppHost host, Visual source, Visual target, double x, Func<Task>? beforeDrop = null)
    {
        var (start, end) = (host.GetCenter(source), GetPoint(host, target, x, 0.5));

        host.Window.MouseDown(start, MouseButton.Left);
        host.Window.MouseMove(start + new Point(10, 5), RawInputModifiers.LeftMouseButton);
        host.Window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        if (beforeDrop != null)
        {
            await beforeDrop();
        }

        host.Window.MouseUp(end, MouseButton.Left);
        await host.LayoutAsync();
    }

    /// <summary>
    /// Drops files and folders from Finder.
    /// </summary>
    public static async Task DropFilesAsync(this AppHost host, Visual target, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            IStorageItem? item = Directory.Exists(path)
                ? await host.Window.StorageProvider.TryGetFolderFromPathAsync(path)
                : await host.Window.StorageProvider.TryGetFileFromPathAsync(path);

            data.Add(DataTransferItem.CreateFile(item!));
        }

        var point = GetPoint(host, target, 0.7, 0.5);
        host.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await host.LayoutAsync();
    }

    /// <summary>
    /// Saves the document with the usual dialog and checks the file with the package checker.
    /// </summary>
    public static async Task<string> SaveAndCheckAsync(this AppHost host)
    {
        var document = host.Document;
        using var dialogs = new TestDialogs(App.Current!.PlatformManager) { SavedFile = Path.Combine(TestEnvironment.CreateFolder(), "Пакет.siq") };

        var isNew = document.Path.Length == 0;
        document.Save.Execute(null);
        await host.WaitAsync(() => document.Path.Length > 0 && !document.Changed && !document.IsSaving, 60000);
        Assert.That(dialogs.SuggestedName, isNew ? Does.StartWith(document.Package.Model.Name) : Is.Null);

        var problems = PackageValidator.CheckFile(document.Path).Findings.Where(finding => finding.Severity != Severity.Info).Select(finding => $"{finding.Place}: {finding.Message}");
        Assert.That(problems, Is.Empty, "The package must be ready to play");
        return document.Path;
    }

    /// <summary>
    /// Presses the key together with Cmd.
    /// </summary>
    public static void PressCommand(this AppHost host, Key key) => host.Press(key, RawInputModifiers.Control);
}
