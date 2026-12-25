using Microsoft.Extensions.DependencyInjection;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.PlatformSpecific;

namespace SIQuester.Mac.Tools;

/// <summary>
/// Opens wizards which create packages automatically.
/// </summary>
internal static class PackageWizards
{
    /// <summary>
    /// System dialogs used by wizards. Replaced in tests.
    /// </summary>
    internal static IWizardDialogs Dialogs { get; set; } = new WizardDialogs();

    static PackageWizards()
    {
        ViewLocator.Register<MediaFolderWizardViewModel>(() => new MediaFolderWizardView());
        ViewLocator.Register<TableImportViewModel>(() => new TableImportView());
    }

    /// <summary>
    /// Opens the wizard which creates a package from a folder with pictures, sound or video.
    /// </summary>
    public static void OpenMediaFolderWizard() => Open(context => new MediaFolderWizardViewModel(context));

    /// <summary>
    /// Opens the wizard which creates a package from a table.
    /// </summary>
    public static void OpenTableImport() => Open(context => new TableImportViewModel(context));

    private static void Open(Func<WizardContext, WizardViewModel> factory)
    {
        if (App.Current is not { } application)
        {
            return;
        }

        // The wizard offers to add questions to the document which is active now
        EditCommands.Flush();
        var main = application.MainViewModel;
        main.DocList.Add(factory(new WizardContext(main, application.Services.GetRequiredService<IDocumentViewModelFactory>(), Dialogs, main.ActiveDocument)));
    }

    /// <summary>
    /// Saves all questions of the document as a table. The table can be edited in a spreadsheet and imported again.
    /// </summary>
    public static void ExportToTable(QDocument document)
    {
        EditCommands.Flush();

        var path = Dialogs.SelectFileToSave(
            Loc.T("Сохранить вопросы в таблицу", "Save questions to a table"),
            document.FileName,
            TableFile.Extension,
            Loc.T("Таблица CSV", "CSV table"));

        if (path == null)
        {
            return;
        }

        try
        {
            var rows = TableWriter.Write(document.Document);
            TableFile.Save(path, rows);

            var losses = TableVerifier.FindLosses(document.Document, rows);
            PlatformManager.Instance.Inform(DescribeExport(document, losses), losses.Count > 0);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Tells what the table does not contain and how to return corrections to the package.
    /// </summary>
    private static string DescribeExport(QDocument document, IReadOnlyList<string> losses)
    {
        var questionCount = document.Package.Rounds.Sum(round => round.Themes.Sum(theme => theme.Questions.Count));
        var hasMedia = document.Images.Files.Count + document.Audio.Files.Count + document.Video.Files.Count + document.Html.Files.Count > 0;

        var parts = new List<string> { $"{Loc.T("Таблица сохранена", "The table is saved")}: {CountText.Questions(questionCount)}." };

        if (losses.Count > 0)
        {
            parts.Add($"{Loc.T("В таблицу не поместилось", "The table cannot hold")}:\n{string.Join('\n', losses.Select(loss => $"• {loss}"))}");
        }

        if (hasMedia)
        {
            parts.Add(Loc.T(
                "Картинки, звук и видео остались в пакете, в таблице записаны только имена файлов.",
                "Pictures, sound and video are left in the package, the table contains names of files only."));
        }

        parts.Add(Loc.T(
            "Чтобы вернуть исправления, откройте этот пакет, выберите «Инструменты → Мастер: пакет из таблицы…», откройте таблицу и внизу страницы укажите «Заменить все раунды».",
            "To return corrections, open this package, select \"Tools → Wizard: package from table…\", open the table and choose \"Replace all rounds\" at the bottom of the page."));

        return string.Join("\n\n", parts);
    }
}
