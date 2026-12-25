using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.PlatformSpecific;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Shows the package logo and allows to select it: from disk, from images of the package or by dragging a picture here.
/// </summary>
public sealed partial class LogoEditor : UserControl
{
    private readonly NodeWatcher<PackageViewModel> _package;

    /// <summary>
    /// Number of the last request: a slow loading must not replace the logo selected after it.
    /// </summary>
    private int _version;

    public LogoEditor()
    {
        InitializeComponent();
        _package = new NodeWatcher<PackageViewModel>(this, Attach, Detach);

        logo.Click += (_, _) => ShowMenu(false);
        logo.ContextRequested += OnContextRequested;
        logoImage.PropertyChanged += Image_PropertyChanged;

        ItemDrag.SetTarget(logo, GetDropPlace);
        DragDrop.SetAllowDrop(logo, true);
        logo.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        logo.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void Attach(PackageViewModel package)
    {
        package.PropertyChanged += Package_PropertyChanged;
        UpdateLogo();
    }

    private void Detach(PackageViewModel package) => package.PropertyChanged -= Package_PropertyChanged;

    private void Package_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Raised also when the file of the logo is replaced, removed or restored
        if (e.PropertyName == nameof(PackageViewModel.Logo))
        {
            UpdateLogo();
        }
    }

    #region Picture

    /// <summary>
    /// Shows the logo. Its file is unpacked in background.
    /// </summary>
    private async void UpdateLogo()
    {
        var version = ++_version;
        var item = _package.Value?.Model.LogoItem;

        defaultLogo.IsVisible = item == null;
        logoError.IsVisible = false;
        logoImage.Media = null;
        ToolTip.SetTip(logo, item == null ? Strings.SetLogo : $"{Strings.PackageLogo}: {item.Value}");

        if (item == null || _package.Value?.Document is not { } document)
        {
            return;
        }

        IMedia? media = null;

        try
        {
            media = await Task.Run(() => document.Wrap(item));
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(LogoEditor), exc.Message);
        }

        if (version == _version)
        {
            logoImage.Media = media;
            logoError.IsVisible = media == null;
        }
    }

    private void Image_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MediaImage.HasErrorProperty && logoImage.Media != null)
        {
            logoError.IsVisible = logoImage.HasError;
        }
    }

    #endregion

    #region Menu

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        ShowMenu(true);
        e.Handled = true;
    }

    private void ShowMenu(bool atPointer)
    {
        if (_package.Value is { } package)
        {
            CreateMenu(package).ShowAt(logo, atPointer);
        }
    }

    /// <summary>
    /// Creates a menu with commands for the logo.
    /// </summary>
    internal static MenuFlyout CreateMenu(PackageViewModel package)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        menu.Items.Add(EditorUi.CreateMenuItem(VmResources.File, () => SelectFile(package)));

        var imageCount = package.Document.Images.Files.Count;

        if (imageCount > 0)
        {
            menu.Items.Add(EditorUi.CreateMenuItem($"{Loc.T("Изображения пакета", "Package images")} ({imageCount})…", () => SelectImage(package)));
        }

        if (package.Model.LogoItem is { } item)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.ExportMediaCommand, () => Export(package, item), "app_export", isEnabled: item.IsRef));
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.RemoveLogo, () => package.RemoveLogo.Execute(null), "app_delete"));
        }

        return menu;
    }

    /// <summary>
    /// Selects a file from disk.
    /// </summary>
    /// <remarks>
    /// The command of the view model can ask for a file itself, but then adding of the file and changing of the logo are two undo steps.
    /// </remarks>
    private static void SelectFile(PackageViewModel package)
    {
        if (PlatformManager.Instance.ShowMediaOpenUI(CollectionNames.ImagesStorageName, !package.HasQualityControl, false) is [var file, ..])
        {
            SetLogo(package, file);
        }
    }

    private static void SetLogo(PackageViewModel package, string file)
    {
        using var change = package.Document.OperationsManager.BeginComplexChange();
        package.SelectLogo.Execute(MediaFiles.Add(package.Document.Images, file));
        change.Commit();
    }

    /// <summary>
    /// Selects one of package images.
    /// </summary>
    private static async void SelectImage(PackageViewModel package)
    {
        try
        {
            if (await MediaPickerWindow.ShowAsync(App.Current?.MainWindow, package.Document, package.Document.Images, false) is [var image, ..])
            {
                package.SelectLogo.Execute(image);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private static void Export(PackageViewModel package, ContentItem item)
    {
        try
        {
            string? path = item.Value;

            if (PlatformManager.Instance.ShowSaveUI(VmResources.ExportMedia, Path.GetExtension(item.Value).TrimStart('.'), null, ref path))
            {
                package.Document.Images.ExportFile(item.Value, path);
            }
        }
        catch (Exception exc)
        {
            PlatformManager.Instance.ShowExclamationMessage($"{VmResources.ExportMediaError}: {exc.GetDescription()}");
        }
    }

    #endregion

    #region Drag and drop

    private DropPlace? GetDropPlace(object item, Point point, bool isCopy) =>
        _package.Value is { } package && item is MediaItemViewModel { Type: CollectionNames.ImagesStorageName } image
            ? new DropPlace(new Rect(logo.Bounds.Size), () => ContentCommands.UseFile(package.Document, image, package.SelectLogo.Execute), true)
            : null;

    /// <summary>
    /// Gets a single picture dragged from Finder.
    /// </summary>
    private static string? GetImageFile(DragEventArgs e)
    {
        var files = (e.DataTransfer.TryGetFiles() ?? []).Select(file => file.TryGetLocalPath()).OfType<string>().ToArray();
        return files.Length == 1 && MediaFiles.GetStorageName(files[0]) == CollectionNames.ImagesStorageName ? files[0] : null;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (GetImageFile(e) != null)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (_package.Value is not { } package || GetImageFile(e) is not { } file)
        {
            return;
        }

        e.Handled = true;

        // Posted: the drag operation must be finished before a message can be shown
        Dispatcher.UIThread.Post(() => EditorUi.Execute(() => SetLogo(package, file)));
    }

    #endregion
}
