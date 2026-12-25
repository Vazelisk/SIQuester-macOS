using Avalonia.Controls;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.PlatformSpecific;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Fills menus which add media content.
/// </summary>
internal static class MediaPicker
{
    /// <summary>
    /// Files are listed in the menu itself when there are not many of them. Packages often contain hundreds of pictures.
    /// </summary>
    private const int MaxMenuFiles = 10;

    /// <summary>
    /// Fills the menu with commands which add a file from disk, an external link and a file of the package.
    /// </summary>
    /// <param name="flyout">Menu to fill. Must be filled every time it is opened.</param>
    /// <param name="target">Content of a question or right answers.</param>
    /// <param name="contentType">Type of added media.</param>
    /// <param name="document">Document which contains the target.</param>
    public static void FillMenu(MenuFlyout flyout, IContentCollection target, string contentType, QDocument document)
    {
        flyout.Items.Clear();

        foreach (var item in CreateItems(target, contentType, document))
        {
            flyout.Items.Add(item);
        }
    }

    /// <summary>
    /// Creates menu items.
    /// </summary>
    public static IReadOnlyList<Control> CreateItems(IContentCollection target, string contentType, QDocument document)
    {
        var items = new List<Control> { EditorUi.CreateMenuItem(VmResources.File, () => AddFiles(target, contentType, document)) };

        if (!document.Package.HasQualityControl)
        {
            items.Add(EditorUi.CreateMenuItem(VmResources.Link, () => target.LinkUri.Execute(contentType)));
        }

        var files = document.GetCollectionByMediaType(contentType).Files;

        if (files.Count == 0)
        {
            return items;
        }

        items.Add(new Separator());

        if (files.Count <= MaxMenuFiles)
        {
            items.AddRange(files
                .OrderBy(file => file.Model.Name, FileNameComparer.Instance)
                .Select(file => EditorUi.CreateMenuItem(file.Model.Name.Replace("_", "__"), () => AddPackageFiles(target, [file], contentType))));
        }
        else
        {
            items.Add(EditorUi.CreateMenuItem($"{Loc.T("Файлы пакета", "Package files")} ({files.Count})…", () => OpenPicker(target, contentType, document)));
        }

        return items;
    }

    /// <summary>
    /// Asks for files on disk and adds them after the current item.
    /// </summary>
    private static void AddFiles(IContentCollection target, string contentType, QDocument document)
    {
        if (target is not ContentItemsViewModel list)
        {
            // Creates a complex answer when it is necessary
            target.AddFile.Execute(contentType);
            return;
        }

        // The dialog is opened before the undo group: nothing can be added to the group while the user is choosing files
        var files = PlatformManager.Instance.ShowMediaOpenUI(
            CollectionNames.GetCollectionName(contentType),
            !document.Package.HasQualityControl,
            list.IsTopLevel);

        if (files != null)
        {
            ContentItemsView.InsertAfterCurrent(list, index => ContentOperations.AddFiles(list, index, files, contentType));
        }
    }

    private static async void OpenPicker(IContentCollection target, string contentType, QDocument document)
    {
        try
        {
            var files = await MediaPickerWindow.ShowAsync(
                App.Current?.MainWindow,
                document,
                document.GetCollectionByMediaType(contentType),
                target is not ContentItemsViewModel { IsTopLevel: false });

            if (files.Count > 0)
            {
                AddPackageFiles(target, files, contentType);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Adds references to files of the package.
    /// </summary>
    internal static void AddPackageFiles(IContentCollection target, IReadOnlyList<MediaItemViewModel> files, string contentType)
    {
        switch (target)
        {
            case ContentItemsViewModel list:
                ContentItemsView.InsertAfterCurrent(list, index => ContentOperations.AddPackageFiles(list, index, files));
                break;

            case AnswersViewModel { OwnerDocument: { } document } answers:
                document.OperationsManager.RecordComplexChange(() =>
                {
                    // The first file creates a complex answer, other ones are added to it
                    answers.LinkFile.Execute((files[0], contentType));

                    if (files.Count > 1 && GetComplexAnswer(answers.Owner) is { } content)
                    {
                        ContentOperations.AddPackageFiles(content, content.Count, files.Skip(1));
                    }
                });

                break;
        }
    }

    private static ContentItemsViewModel? GetComplexAnswer(QuestionViewModel question) =>
        question.Parameters.FirstOrDefault(parameter => parameter.Key == QuestionParameterNames.Answer).Value?.ContentValue;
}
