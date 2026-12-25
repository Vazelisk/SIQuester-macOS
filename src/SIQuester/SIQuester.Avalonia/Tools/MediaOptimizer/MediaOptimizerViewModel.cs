using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.ComponentModel;
using System.Diagnostics;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Reduces the size of package media: compresses images, merges identical files, removes unused ones.
/// </summary>
/// <remarks>
/// Images are really compressed before the user makes a decision, so the shown sizes are exact. The document is changed only by <see cref="Apply" />.
/// </remarks>
public sealed class MediaOptimizerViewModel : PackageToolViewModel
{
    private static readonly TimeSpan OptionsDelay = TimeSpan.FromMilliseconds(600);

    private readonly DelayedOperation _loading;
    private readonly DelayedOperation _processing;

    /// <summary>
    /// Reduced images which are not used by the document. They are deleted when they are not needed any more.
    /// </summary>
    /// <remarks>
    /// Applied files belong to the document: until it is saved, they are the only copies of its media.
    /// </remarks>
    private readonly HashSet<string> _temporaryFiles = [];

    private IReadOnlyList<MediaFile> _files = [];
    private bool _isUpdating;
    private bool _isStartRequired = true;

    public MediaOptimizerViewModel(QDocument document) : base(document)
    {
        _loading = new DelayedOperation(TimeSpan.Zero, LoadAsync, exc => MainViewModel.ShowError(exc));
        _processing = new DelayedOperation(OptionsDelay, ProcessAsync, exc => MainViewModel.ShowError(exc));
        _loading.Run();
    }

    #region Options

    /// <summary>
    /// Maximum length of the larger side in pixels.
    /// </summary>
    public int MaxSize { get; set => SetOption(ref field, value); } = 1920;

    public int Quality { get; set => SetOption(ref field, value); } = 85;

    /// <summary>
    /// Save PNG and WebP images without transparent parts as JPEG.
    /// </summary>
    public bool ConvertToJpeg { get; set => SetOption(ref field, value); } = true;

    private void SetOption<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (Set(ref field, value, propertyName))
        {
            ResetResults();
            IsBusy = true;
            _processing.Request();
        }
    }

    #endregion

    #region Files

    /// <summary>
    /// Explains why the file cannot be renamed or merged with another one.
    /// </summary>
    private static string PinnedReason => Loc.T("на файл есть ссылка, которую редактор не меняет", "there is a reference which the editor does not update");

    /// <summary>
    /// All images of the package.
    /// </summary>
    public IReadOnlyList<ImageRow> Images { get; private set => Set(ref field, value); } = [];

    /// <summary>
    /// Used files whose content is equal to another used file.
    /// </summary>
    public IReadOnlyList<ExtraFileRow> Duplicates { get; private set => Set(ref field, value); } = [];

    /// <summary>
    /// Files which are not used by the package.
    /// </summary>
    public IReadOnlyList<ExtraFileRow> Unused { get; private set => Set(ref field, value); } = [];

    public string ImagesTitle { get; private set => Set(ref field, value); } = Loc.T("Изображения", "Images");

    public string DuplicatesTitle { get; private set => Set(ref field, value); } = Loc.T("Одинаковые файлы", "Identical files");

    public string UnusedTitle { get; private set => Set(ref field, value); } = Loc.T("Неиспользуемые файлы", "Unused files");

    /// <summary>
    /// 0 - by size, 1 - by gain, 2 - by name.
    /// </summary>
    public int SortMode
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Images = Sort(Images);
            }
        }
    }

    private IReadOnlyList<ImageRow> Sort(IEnumerable<ImageRow> rows) => SortMode switch
    {
        1 => [.. rows.OrderByDescending(row => row.Gain).ThenByDescending(row => row.File.Length)],
        2 => [.. rows.OrderBy(row => row.Name, FileNameComparer.Instance)],
        _ => [.. rows.OrderByDescending(row => row.File.Length)]
    };

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            await LoadFilesAsync(cancellationToken);
        }
        catch (Exception exc) when (exc is not OperationCanceledException)
        {
            ProgressText = "";
            IsBusy = false;
            throw;
        }

        if (_isStartRequired)
        {
            _processing.Run();
        }
        else
        {
            // Files have been just compressed: the same work is repeated only on request
            ProgressText = "";
            IsBusy = false;
        }
    }

    private async Task LoadFilesAsync(CancellationToken cancellationToken)
    {
        var files = await MediaFile.LoadAsync(Document, cancellationToken);
        var usage = new MediaUsage(Document.Document.Package);
        var used = files.Where(file => usage.IsUsed(file.ContentType, file.Name)).ToArray();
        var duplicates = await Task.Run(() => FileComparer.FindEqual(used, file => (file.Category, file.Length), file => file.Open(), cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        _files = files;
        Images = Sort(files.Where(file => file.Category == CollectionNames.ImagesStorageName).Select(file => new ImageRow(file, null)));

        Unused = [.. files.Except(used).Select(file => new ExtraFileRow(file, null, null))];

        Duplicates =
        [
            .. duplicates.SelectMany(group => group.Skip(1).Select(file => new ExtraFileRow(
                file,
                group[0],
                usage.IsPinned(file.ContentType, file.Name) ? PinnedReason : null)))
        ];

        foreach (var row in Images.Concat<MediaRow>(Duplicates).Concat(Unused))
        {
            row.PropertyChanged += Row_PropertyChanged;
        }

        ImagesTitle = $"{Loc.T("Изображения", "Images")} ({Images.Count})";
        DuplicatesTitle = $"{Loc.T("Одинаковые файлы", "Identical files")} ({Duplicates.Count})";
        UnusedTitle = $"{Loc.T("Неиспользуемые файлы", "Unused files")} ({Unused.Count})";

        UpdateTotals();
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaRow.IsChecked) && !_isUpdating)
        {
            UpdateTotals();
        }
    }

    /// <summary>
    /// Marks or clears all rows which can be changed.
    /// </summary>
    internal void CheckAll(IEnumerable<MediaRow> rows, bool isChecked)
    {
        _isUpdating = true;

        try
        {
            foreach (var row in rows)
            {
                row.IsChecked = isChecked && row is ImageRow { IsReduced: true } or ExtraFileRow { CanRemove: true };
            }
        }
        finally
        {
            _isUpdating = false;
        }

        UpdateTotals();
    }

    #endregion

    #region Processing

    /// <summary>
    /// Are files being loaded or processed.
    /// </summary>
    public bool IsBusy
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                UpdateTotals();
            }
        }
    }

    /// <summary>
    /// Are there images which have not been compressed: the processing has been stopped or files have been changed.
    /// </summary>
    public bool CanContinue => !IsBusy && Images.Any(IsWaiting);

    public string ContinueText => Images.Any(row => row.Result != null)
        ? Loc.T("Продолжить", "Continue")
        : Loc.T("Сжать ещё раз", "Compress again");

    public int ProcessedCount { get; private set => Set(ref field, value); }

    public int TotalCount { get; private set => Set(ref field, value); } = 1;

    public string ProgressText { get; private set => Set(ref field, value); } = Loc.T("Чтение файлов…", "Reading files…");

    private static bool IsWaiting(ImageRow row) => row.SkipReason == null && row.Result == null;

    /// <summary>
    /// Folder with reduced images. Files which are used by the document must exist until the application is closed.
    /// </summary>
    private static string CreateFolderName() =>
        Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, $"optimized-{Guid.NewGuid():N}");

    private async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var rows = Images.Where(IsWaiting).ToDictionary(row => row.File);
        TotalCount = Math.Max(1, rows.Count);
        ProcessedCount = 0;
        ProgressText = GetProgressText();
        IsBusy = true;

        var usage = new MediaUsage(Document.Document.Package);
        var options = new ImageOptimizerOptions(MaxSize, Quality, ConvertToJpeg);

        try
        {
            await ImageOptimizer.OptimizeAsync(
                rows.Keys,
                options,
                CreateFolderName(),
                (file, result) => Dispatcher.UIThread.Post(() => ShowResult(rows[file], result, usage, cancellationToken), DispatcherPriority.Background),
                cancellationToken);

            // Results are posted with the same priority, so all of them are shown before this line
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested) // Otherwise the processing has been stopped or started again
            {
                ProgressText = "";
                IsBusy = false;

                if (SortMode == 1)
                {
                    Images = Sort(Images);
                }
            }
        }
    }

    private void ShowResult(ImageRow row, ImageResult result, MediaUsage usage, CancellationToken cancellationToken)
    {
        if (result.NewPath != null)
        {
            _temporaryFiles.Add(result.NewPath);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            Delete(result); // The options have been changed
            return;
        }

        _isUpdating = true;

        try
        {
            row.SetResult(result, GetForbiddenReason(row.File, result, usage));
        }
        finally
        {
            _isUpdating = false;
        }

        ProcessedCount++;

        // The totals are calculated for all images, and results of thousands of small images come at once
        if (Stopwatch.GetElapsedTime(_totalsTime) > TotalsInterval)
        {
            ProgressText = GetProgressText();
            UpdateTotals();
        }
    }

    private static readonly TimeSpan TotalsInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Time of the last calculation of totals.
    /// </summary>
    private long _totalsTime;

    private string? GetForbiddenReason(MediaFile file, ImageResult result, MediaUsage usage)
    {
        if (result.Status != ImageResultStatus.Reduced)
        {
            return null;
        }

        if (result.IsConverted && usage.IsPinned(file.ContentType, file.Name))
        {
            return PinnedReason;
        }

        return MediaEditor.IsAllowed(Document, file.Category, result.NewLength)
            ? null
            : Loc.T("всё ещё слишком большое для контроля качества", "still too large for the quality control");
    }

    private string GetProgressText() => Loc.T($"Сжатие: {ProcessedCount} из {TotalCount}", $"Compressing: {ProcessedCount} of {TotalCount}");

    /// <summary>
    /// Stops the processing. Ready results can be applied.
    /// </summary>
    internal void Stop()
    {
        if (!IsBusy)
        {
            return;
        }

        _processing.Cancel();
        ProgressText = Loc.T($"Остановлено: сжато {ProcessedCount} из {TotalCount}", $"Stopped: {ProcessedCount} of {TotalCount} are compressed");
        IsBusy = false;
    }

    /// <summary>
    /// Processes images which have not been processed because of the stop.
    /// </summary>
    internal void Continue() => _processing.Run();

    private void ResetResults()
    {
        _isUpdating = true;

        try
        {
            foreach (var row in Images)
            {
                Delete(row.Result);
                row.SetResult(null);
            }
        }
        finally
        {
            _isUpdating = false;
        }

        UpdateTotals();
    }

    /// <summary>
    /// Deletes a reduced image if it is not used by the document.
    /// </summary>
    private void Delete(ImageResult? result)
    {
        if (result?.NewPath is not { } path || !_temporaryFiles.Remove(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            // The whole temporary folder is removed when the application is closed
            FileLog.Write("Warning", nameof(MediaOptimizerViewModel), exc.Message);
        }
    }

    /// <summary>
    /// Waits until all images are processed.
    /// </summary>
    internal async Task WaitAsync()
    {
        while (_loading.IsActive || _processing.IsActive)
        {
            await _loading.Current;

            if (_processing.IsWaiting)
            {
                _processing.Run();
            }

            await _processing.Current;
        }
    }

    #endregion

    #region Totals

    /// <summary>
    /// Size of media files before and after the changes.
    /// </summary>
    public string SizeText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Saved size.
    /// </summary>
    public string GainText { get; private set => Set(ref field, value); } = "";

    public string LimitText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Used part of the maximum package size in percents before the changes.
    /// </summary>
    public double OldPercent { get; private set => Set(ref field, value); }

    /// <summary>
    /// Used part of the maximum package size in percents after the changes.
    /// </summary>
    public double NewPercent { get; private set => Set(ref field, value); }

    /// <summary>
    /// Will the package be too large even after the changes.
    /// </summary>
    public bool IsLimitExceeded { get; private set => Set(ref field, value); }

    public bool CanApply { get; private set => Set(ref field, value); }

    /// <summary>
    /// Gets files to change. A removed file is not compressed.
    /// </summary>
    private (ImageRow[] Images, ExtraFileRow[] Duplicates, ExtraFileRow[] Unused) GetPlan()
    {
        var duplicates = Duplicates.Where(row => row is { IsChecked: true, CanRemove: true }).ToArray();
        var unused = Unused.Where(row => row is { IsChecked: true, CanRemove: true }).ToArray();
        var removed = duplicates.Concat(unused).Select(row => row.File).ToHashSet();

        return ([.. Images.Where(row => row is { IsChecked: true, IsReduced: true } && !removed.Contains(row.File))], duplicates, unused);
    }

    private void UpdateTotals()
    {
        _totalsTime = Stopwatch.GetTimestamp();
        var plan = GetPlan();
        var oldSize = _files.Sum(file => file.Length);
        var gain = plan.Images.Sum(row => row.Gain) + plan.Duplicates.Sum(row => row.File.Length) + plan.Unused.Sum(row => row.File.Length);
        var limitMb = PackageTotals.GetSizeLimit(Document.Package.HasQualityControl);
        var limit = limitMb * 1024.0 * 1024;

        SizeText = gain > 0 ? $"{FileSize.Format(oldSize)} → {FileSize.Format(oldSize - gain)}" : FileSize.Format(oldSize);
        GainText = gain > 0 ? $"−{FileSize.Format(gain)} ({Math.Round(100.0 * gain / oldSize)} %)" : "";
        LimitText = Loc.T($"Игровой сервер принимает пакеты до {limitMb} МБ", $"The game server accepts packages up to {limitMb} MB");
        OldPercent = Math.Min(100, 100 * oldSize / limit);
        NewPercent = Math.Min(100, 100 * (oldSize - gain) / limit);
        IsLimitExceeded = oldSize - gain > limit;
        CanApply = !IsBusy && plan.Images.Length + plan.Duplicates.Length + plan.Unused.Length > 0;
        OnPropertyChanged(nameof(CanContinue));
        OnPropertyChanged(nameof(ContinueText));
    }

    #endregion

    /// <summary>
    /// Changes the document. The whole operation is a single undo step.
    /// </summary>
    internal void Apply()
    {
        if (!CanApply)
        {
            return;
        }

        var plan = GetPlan();
        var gain = GainText;

        // From this moment the files belong to the document
        _temporaryFiles.ExceptWith(plan.Images.Select(row => row.Result!.NewPath!));

        Change(() =>
        {
            MediaEditor.Optimize(
                Document,
                plan.Images.Select(row => (row.File, row.Result!)),
                plan.Duplicates.Select(row => (row.File, row.Original!)),
                plan.Unused.Select(row => row.File));

            return $"{Loc.T("Готово", "Done")}{(gain.Length > 0 ? $": {gain}" : "")}. {Loc.T("Сохраните пакет, чтобы уменьшить файл", "Save the package to reduce the file")}";
        });
    }

    /// <inheritdoc />
    protected override void OnPackageChanged()
    {
        _isStartRequired = false;
        ResetResults();
        _loading.Run();
    }

    protected override void Dispose(bool disposing)
    {
        _loading.Dispose();
        _processing.Dispose();

        foreach (var row in Images)
        {
            Delete(row.Result);
        }

        base.Dispose(disposing);
    }
}
