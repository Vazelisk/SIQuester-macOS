using Avalonia.Input;
using Avalonia.Input.Platform;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.Contracts.Host;
using System.Collections.Concurrent;

namespace SIQuester.Mac.Services;

/// <summary>
/// Implements synchronous clipboard contract over the asynchronous Avalonia clipboard.
/// </summary>
/// <remarks>
/// Text formats are stored under application-specific names, so the data survives between application windows and restarts.
/// </remarks>
internal sealed class MacClipboardService : IClipboardService
{
    private static readonly ConcurrentDictionary<string, DataFormat<string>> Formats = new();

    /// <summary>
    /// Provides current clipboard. Set when the main window is created.
    /// </summary>
    internal static Func<IClipboard?> ClipboardProvider { get; set; } = () => null;

    internal static DataFormat<string> GetFormat(string format) =>
        Formats.GetOrAdd(format, static name => DataFormat.CreateStringApplicationFormat(name));

    public bool ContainsData(string format) => GetText(format) != null;

    public object? GetData(string format) => GetText(format);

    private static string? GetText(string format)
    {
        var clipboard = ClipboardProvider();
        return clipboard == null ? null : SyncRunner.Run(() => clipboard.TryGetValueAsync(GetFormat(format)));
    }

    public void SetData(string format, object data)
    {
        var clipboard = ClipboardProvider();

        if (clipboard == null || data is not string text)
        {
            return;
        }

        SyncRunner.Run(() => clipboard.SetValueAsync(GetFormat(format), text));
    }

    /// <summary>
    /// Gets plain clipboard text.
    /// </summary>
    internal static string? TryGetText()
    {
        var clipboard = ClipboardProvider();
        return clipboard == null ? null : SyncRunner.Run(clipboard.TryGetTextAsync);
    }

    /// <summary>
    /// Puts plain text to the clipboard.
    /// </summary>
    internal static void SetText(string text)
    {
        var clipboard = ClipboardProvider();

        if (clipboard != null)
        {
            SyncRunner.Run(() => clipboard.SetTextAsync(text));
        }
    }
}
