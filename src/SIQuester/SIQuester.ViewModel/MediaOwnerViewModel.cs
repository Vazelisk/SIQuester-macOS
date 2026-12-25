using SIPackages.Models;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Properties;

namespace SIQuester.ViewModel;

/// <summary>
/// Represents an media owner view model.
/// </summary>
/// <remarks>
/// Supports asynchronous media load.
/// </remarks>
/// <inheritdoc cref="ModelViewBase" />
public abstract class MediaOwnerViewModel : ModelViewBase, IMediaOwner
{
    private IMedia? _mediaSource = null;

    private Task<IMedia?>? _mediaLoading = null;

    private readonly object _mediaLoadingLock = new();

    private bool _mediaLoaded = false;

    /// <summary>
    /// Media source object.
    /// </summary>
    public IMedia? MediaSource
    {
        get
        {
            if (_mediaSource == null && !_mediaLoaded && _mediaLoading == null)
            {
                LoadMediaNoWait();
            }

            return _mediaSource;
        }
        set
        {
            if (_mediaSource != value)
            {
                _mediaSource = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Media item type.
    /// </summary>
    public abstract string Type { get; }

    private string? _errorMessage;

    /// <summary>
    /// View model current error message (or null if there is no error).
    /// </summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        set { if (_errorMessage != value) { _errorMessage = value; OnPropertyChanged(); } }
    }

    /// <summary>
    /// Can the media be loaded now. A deleted item has no document, but its deletion can be undone.
    /// </summary>
    protected virtual bool CanLoadMedia => true;

    protected abstract IMedia GetMedia();

    protected abstract void OnError(Exception exc);

    private IMedia? LoadMedia()
    {
        var isLoaded = true;

        try
        {
            var media = GetMedia();
            MediaSource = media;
            ErrorMessage = DetectErrorMessage(media);
        }
        catch (Exception) when (!CanLoadMedia)
        {
            isLoaded = false; // The item has been deleted while it was waiting. When it returns, its media is requested again
        }
        catch (Exception exc)
        {
            // Views show the message near the item. A package can contain many broken links, so a dialog for each of them is not an option
            MediaSource = null;
            ErrorMessage = exc.GetDescription();
        }
        finally
        {
            lock (_mediaLoadingLock)
            {
                _mediaLoaded = isLoaded;

                if (!isLoaded)
                {
                    _mediaLoading = null;
                }
            }
        }

        return _mediaSource;
    }

    private string? DetectErrorMessage(IMedia media)
    {
        var extension = Path.GetExtension(media.Uri).ToLowerInvariant();

        var sizeWarning = AppSettings.Default.CheckFileSize && Quality.FileSizeMb.TryGetValue(Type, out var recommendedMaxSize)
            && media.StreamLength > recommendedMaxSize * 1024 * 1024
                ? string.Format(Resources.MediaFileSizeExceedsRecommendedValue, recommendedMaxSize)
                : null;

        var extensionWarning = Quality.FileExtensions.TryGetValue(Type, out var recommendedExtensions)
            && !recommendedExtensions.Contains(extension)
                ? string.Format(Resources.MediaFileExtensionIsNotRecommended, string.Join(',', recommendedExtensions))
                : null;

        return sizeWarning == null ? extensionWarning : (extensionWarning == null ? sizeWarning : $"{sizeWarning} {extensionWarning}");
    }

    public async ValueTask<IMedia?> LoadMediaAsync(CancellationToken cancellationToken = default)
    {
        if (_mediaLoaded)
        {
            return _mediaSource;
        }

        lock (_mediaLoadingLock)
        {
            if (_mediaLoaded)
            {
                return _mediaSource;
            }

            _mediaLoading ??= LoadInBackgroundAsync();
        }

        return await _mediaLoading.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Limits the number of files that are loaded at once. Loading occupies a thread, and hundreds of pictures would leave no threads for saving.
    /// </summary>
    private static readonly SemaphoreSlim LoadingLimit = new(4);

    private async Task<IMedia?> LoadInBackgroundAsync()
    {
        await LoadingLimit.WaitAsync().ConfigureAwait(false);

        try
        {
            return await Task.Run(LoadMedia).ConfigureAwait(false);
        }
        finally
        {
            LoadingLimit.Release();
        }
    }

    /// <summary>
    /// Forgets the loaded media and loads it again (e.g. after the file became available).
    /// </summary>
    public void ReloadMedia()
    {
        Task? pending;

        lock (_mediaLoadingLock)
        {
            if (!_mediaLoaded && _mediaLoading == null)
            {
                return; // Media has not been requested yet
            }

            pending = _mediaLoading;
        }

        // Let a load that is already running finish first, otherwise it would overwrite the new result
        (pending ?? Task.CompletedTask).ContinueWith(_ =>
        {
            lock (_mediaLoadingLock)
            {
                _mediaLoaded = false;
                _mediaLoading = null;
            }

            LoadMediaNoWait();
        }, TaskScheduler.Default);
    }

    private async void LoadMediaNoWait()
    {
        try
        {
            await LoadMediaAsync();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }
}
