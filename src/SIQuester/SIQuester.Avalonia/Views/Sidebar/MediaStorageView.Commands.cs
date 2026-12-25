using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using CoreStrings = SIQuester.ViewModel.Properties.Resources;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Sidebar;

/// <content>
/// Commands of files: buttons, context menu, keyboard.
/// </content>
public sealed partial class MediaStorageView : ISelectionEditor
{
    #region Menu

    private IEnumerable<Control> CreateMenu()
    {
        if (_document is not { } document)
        {
            yield break;
        }

        if (list.SelectedItem is not MediaFileItem item)
        {
            yield return DocumentMenus.Item($"{Strings.Add}…", AddFiles, icon: "app_add");
            yield break;
        }

        var files = SelectedFiles;

        if (files.Count == 1)
        {
            yield return DocumentMenus.Item(Loc.T("Открыть", "Open"), () => Open(item), null, item.IsImage ? "app_image" : "app_play", new KeyGesture(Key.Space));
            yield return CreateUsageItem(document, item);
        }

        yield return DocumentMenus.Item(
            files.Count == 1 ? Loc.T("Добавить в активный вопрос", "Add to the active question") : string.Format(Loc.T("Добавить в активный вопрос ({0})", "Add to the active question ({0})"), files.Count),
            () => AddToQuestion(document, files),
            icon: "app_add",
            isEnabled: GetActiveContent(document) != null);

        if (files.Count == 1 && item.IsImage)
        {
            yield return DocumentMenus.Item(
                Loc.T("Сделать логотипом пакета", "Use as package logo"),
                () => DocumentCommands.Edit(document, document.Package.SelectLogo, item.File));
        }

        yield return new Separator();
        yield return DocumentMenus.Item(Strings.Copy, CopySelection, null, "app_copy", PlatformKeys.Command(Key.C));

        if (files.Count == 1)
        {
            yield return DocumentMenus.Item(Loc.T("Переименовать…", "Rename…"), () => StartRename(item), null, "app_edit", new KeyGesture(Key.Enter));
        }

        if (item.IsImage)
        {
            yield return DocumentMenus.Item(Strings.Compress, () => Compress(files), icon: "app_lightning");
        }

        yield return DocumentMenus.Item(Strings.ExportMediaCommand, () => Export(files), icon: "app_save");
        yield return new Separator();
        yield return DocumentMenus.Item(files.Count > 1 ? $"{Strings.Delete} ({files.Count})" : Strings.Delete, () => Delete(files), null, "app_delete", PlatformKeys.Command(Key.Back));
    }

    /// <summary>
    /// Creates an item which shows the question with the file. If there are several questions, they are listed.
    /// </summary>
    private static MenuItem CreateUsageItem(QDocument document, MediaFileItem item) => item.Places.Count > 1
        ? EditorUi.CreateSubmenu(
            Strings.NavigateToUsage,
            item.Places.Take(30).Select(place => DocumentMenus.Item(DocumentNodes.GetPath(place.Node), () => MediaUsage.NavigateNext(document, [place]))),
            "app_right")
        : DocumentMenus.Item(Strings.NavigateToUsage, () => MediaUsage.NavigateNext(document, item.Places), icon: "app_right", isEnabled: item.IsUsed);

    #endregion

    #region Buttons

    /// <summary>
    /// Gets files processed by a button of a file: all selected files if the file is one of them.
    /// </summary>
    private IReadOnlyList<MediaItemViewModel> GetFiles(object? sender)
    {
        if (sender is not Control { DataContext: MediaFileItem item })
        {
            return [];
        }

        var files = SelectedFiles;
        return files.Contains(item.File) ? files : [item.File];
    }

    private void OnOpenClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: MediaFileItem item })
        {
            Open(item);
        }
    }

    private void OnUsageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: MediaFileItem item } && _document is { } document)
        {
            EditCommands.Flush();
            MediaUsage.NavigateNext(document, item.Places);
        }
    }

    private void OnRenameClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: MediaFileItem item })
        {
            StartRename(item);
        }
    }

    private void OnCompressClick(object? sender, RoutedEventArgs e) => Compress(GetFiles(sender));

    private void OnExportClick(object? sender, RoutedEventArgs e) => Export(GetFiles(sender));

    private void OnDeleteClick(object? sender, RoutedEventArgs e) => Delete(GetFiles(sender));

    #endregion

    #region Keyboard

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || list.SelectedItem is not MediaFileItem item)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Space:
                Open(item);
                e.Handled = true;
                break;

            case Key.Enter or Key.F2:
                StartRename(item);
                e.Handled = true;
                break;
        }
    }

    private void OnListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { DataContext: MediaFileItem item } source && source.FindAncestor<Button>() == null)
        {
            Open(item);
        }
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when !string.IsNullOrEmpty(filterBox.Text):
                filterBox.Text = "";
                e.Handled = true;
                break;

            case Key.Down or Key.Enter when list.ItemCount > 0:
                _files?.Flush();
                FocusSelectedFile();
                e.Handled = true;
                break;
        }
    }

    private void FocusSelectedFile()
    {
        if (list.SelectedIndex < 0)
        {
            list.SelectedIndex = 0; // Several selected files stay selected
        }

        list.ScrollIntoView(list.SelectedIndex);
        list.ContainerFromIndex(list.SelectedIndex)?.Focus(NavigationMethod.Directional);
    }

    /// <summary>
    /// Moves the focus to the list of files after it has been shown.
    /// </summary>
    /// <remarks>
    /// The priority is lower than the one of <see cref="ShowCurrentFile" />: the current file must be selected already.
    /// </remarks>
    internal void FocusList() => Dispatcher.UIThread.Post(FocusPanel, DispatcherPriority.ContextIdle);

    /// <summary>
    /// Returns the focus to the list if it has disappeared together with the row of a deleted, renamed or moved file.
    /// </summary>
    /// <remarks>
    /// The file stays selected, so the user goes on with it. Without the focus Cmd+Backspace would delete the active question instead.
    /// </remarks>
    private void RestoreFocus() => Dispatcher.UIThread.Post(() =>
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() == null)
        {
            FocusPanel();
        }
    }, DispatcherPriority.ContextIdle);

    private void FocusPanel()
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        if (list.ItemCount > 0)
        {
            FocusSelectedFile();
        }
        else
        {
            filterBox.Focus();
        }
    }

    #endregion

    #region Selected files

    bool ISelectionEditor.HasSelection => list.SelectedItem != null;

    /// <summary>
    /// Copies selected files. They can be pasted to a question, to another package or to Finder.
    /// </summary>
    public async void CopySelection()
    {
        if (_storage is not { } storage || SelectedFiles is not { Count: > 0 } files)
        {
            return;
        }

        try
        {
            await MediaFileOperations.CopyAsync(storage, files);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Files of the package are not cut, as in Finder: questions refer to them.
    /// </summary>
    void ISelectionEditor.CutSelection() { }

    /// <summary>
    /// Deletes selected files. Called when the Delete key is pressed.
    /// </summary>
    public void DeleteSelection() => Delete(SelectedFiles);

    #endregion

    private void AddFiles()
    {
        if (_document is { } document && _storage is { } storage)
        {
            ShowAdded(MediaFileOperations.AddFromDialog(document, storage));
        }
    }

    /// <summary>
    /// Adds files dropped from Finder or pasted from the clipboard.
    /// </summary>
    internal void AddFiles(IReadOnlyList<string> paths)
    {
        if (_document is { } document && _storage is { } storage)
        {
            ShowAdded(MediaFileOperations.AddDropped(document, storage, paths));
        }
    }

    private void ShowAdded(IReadOnlyList<MediaItemViewModel> files)
    {
        if (files.Count > 0 && _storage is { } storage)
        {
            resultText.Text = files.Count == 1 ? "" : $"{Loc.T("Добавлено файлов", "Files added")}: {files.Count}";
            storage.CurrentFile = files[0];
        }
    }

    /// <summary>
    /// Plays sound and video. Pictures and HTML pages are opened by the default application.
    /// </summary>
    private static async void Open(MediaFileItem item)
    {
        try
        {
            if (await item.File.LoadMediaAsync() is not { } media)
            {
                return;
            }

            if (item.File.Type is CollectionNames.AudioStorageName or CollectionNames.VideoStorageName)
            {
                MediaPlayback.Play(media, item.Name, item.File.Type == CollectionNames.VideoStorageName);
            }
            else
            {
                MediaPlayback.OpenExternally(media, item.Name);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Gets a list which receives files: the edited one or the body of the active question.
    /// </summary>
    private static ContentItemsViewModel? GetActiveContent(QDocument document) =>
        document.ActiveItem as ContentItemsViewModel
        ?? (document.ActiveNode is QuestionViewModel question && question.Parameters.TryGetValue(QuestionParameterNames.Question, out var body) ? body.ContentValue : null);

    private static void AddToQuestion(QDocument document, IReadOnlyList<MediaItemViewModel> files)
    {
        if (GetActiveContent(document) is { } content && CollectionNames.TryGetContentType(files[0].Type) is { } contentType)
        {
            MediaPicker.AddPackageFiles(content, files, contentType);
        }
    }

    /// <summary>
    /// Are pictures being compressed now.
    /// </summary>
    private bool _isCompressing;

    private async void Compress(IReadOnlyList<MediaItemViewModel> files)
    {
        if (_document is not { } document || _storage is not { } storage || files.Count == 0 || _isCompressing)
        {
            return;
        }

        _isCompressing = true;

        try
        {
            var progress = new Progress<int>(count =>
            {
                if (_isCompressing)
                {
                    resultText.Text = Loc.T($"Сжатие: {count} из {files.Count}", $"Compressing: {count} of {files.Count}");
                }
            });

            resultText.Text = await MediaFileOperations.CompressAsync(document, storage, files, progress);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
        finally
        {
            _isCompressing = false;
        }
    }

    private async void Export(IReadOnlyList<MediaItemViewModel> files)
    {
        if (_storage is not { } storage)
        {
            return;
        }

        if (files.Count == 1)
        {
            await MediaFileOperations.ExportAsync(storage, files[0]);
        }
        else if (files.Count > 1 && App.Current?.PlatformManager.SelectFolder(CoreStrings.ExportMedia) is { } folder)
        {
            resultText.Text = $"{Loc.T("Выгружено файлов", "Files exported")}: {await MediaFileOperations.ExportAsync(storage, files, folder)}";
        }
    }

    private void Delete(IReadOnlyList<MediaItemViewModel> files)
    {
        if (_document is not { } document || _storage is not { } storage || _files is not { } visibleFiles || files.Count == 0)
        {
            return;
        }

        var items = visibleFiles.Items.ToArray();
        var index = Array.FindLastIndex(items, item => files.Contains(item.File));

        MediaFileOperations.Delete(document, storage, files);

        if (storage.Files.Contains(files[0]))
        {
            return; // Cancelled
        }

        resultText.Text = "";

        // The next file is selected, so several files can be deleted one after another
        var next = items.Skip(index + 1).Concat(items.Take(index + 1).Reverse()).FirstOrDefault(item => storage.Files.Contains(item.File));
        storage.CurrentFile = next?.File;
    }

    /// <summary>
    /// Shows a field for a new file name.
    /// </summary>
    private void StartRename(MediaFileItem item)
    {
        if (_storage is not { } storage || _document is not { } document || list.ContainerFromItem(item) is not { } container)
        {
            return;
        }

        list.SelectedItem = item;
        var editor = new MediaNameEditor(item.Name, [.. storage.Files.Where(file => file != item.File).Select(file => file.Name)]);
        var flyout = new Flyout { Content = editor, Placement = PlacementMode.BottomEdgeAlignedRight };
        var isCompleted = false;

        editor.Completed += name =>
        {
            isCompleted = true;
            flyout.Hide();

            if (name != null)
            {
                resultText.Text = "";
                MediaFileOperations.Rename(document, item.File, name);
                ShowCurrentFile();
                RestoreFocus();
            }
        };

        // A click outside accepts the name as in Finder
        flyout.Closed += (_, _) =>
        {
            if (!isCompleted)
            {
                editor.TryAccept();
            }
        };

        flyout.ShowAt(container);
    }
}
