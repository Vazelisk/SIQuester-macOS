using Avalonia.Input;
using Avalonia.Input.Platform;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text.Json;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Copies content items between questions and packages through the system clipboard.
/// </summary>
internal static class ContentClipboard
{
    /// <summary>
    /// Clipboard format of content items. Whole questions have their own format.
    /// </summary>
    private const string FormatName = "siqcontent";

    /// <summary>
    /// Copies items. Their texts can be also pasted to any text field.
    /// </summary>
    public static void Copy(IReadOnlyList<ContentItemViewModel> items)
    {
        if (items.Count == 0 || items[0].Owner?.OwnerDocument is not { } document || MacClipboardService.ClipboardProvider() is not { } clipboard)
        {
            return;
        }

        var item = new DataTransferItem();
        item.Set(MacClipboardService.GetFormat(FormatName), JsonSerializer.Serialize(ContentOperations.CreateData(document, items)));

        var text = string.Join(Environment.NewLine, items.Where(content => content.Model.Type == ContentTypes.Text).Select(content => content.Model.Value));

        if (text.Length > 0)
        {
            item.SetText(text);
        }

        var data = new DataTransfer();
        data.Add(item);

        SyncRunner.Run(() => clipboard.SetDataAsync(data));
    }

    /// <summary>
    /// Are there any content items in the clipboard.
    /// </summary>
    public static bool HasItems() => GetText() != null;

    /// <summary>
    /// Is there anything that can be added to a question: copied items, files from Finder or a picture, e.g. a screenshot.
    /// </summary>
    public static bool CanPaste() => HasItems()
        || MacClipboardService.ClipboardProvider() is { } clipboard
        && SyncRunner.Run(() => clipboard.GetDataFormatsAsync(), []) is var formats
        && (formats.Contains(DataFormat.File) || formats.Contains(DataFormat.Bitmap));

    private static string? GetText() =>
        MacClipboardService.ClipboardProvider() is { } clipboard
            ? SyncRunner.Run(() => clipboard.TryGetValueAsync(MacClipboardService.GetFormat(FormatName)))
            : null;

    /// <summary>
    /// Inserts copied items into the list.
    /// </summary>
    /// <returns>Added items. Nothing is changed when there are no items in the clipboard.</returns>
    public static IReadOnlyList<ContentItemViewModel> Paste(ContentItemsViewModel list, int index)
    {
        if (list.OwnerDocument is not { } document
            || GetText() is not { } text
            || JsonSerializer.Deserialize<InfoOwnerData>(text) is not { } data)
        {
            return [];
        }

        using var change = document.OperationsManager.BeginComplexChange();

        var models = ContentOperations.Import(document, data).Where(model => ContentOperations.CanContain(list, model.Type)).ToArray();
        var added = ContentOperations.Insert(list, index, models);

        if (added.Count > 0)
        {
            change.Commit();
        }

        return added;
    }
}
