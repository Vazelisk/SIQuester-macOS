using SIQuester.Mac.Converters;
using SIQuester.ViewModel;
using System.ComponentModel;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces.Loading;

/// <summary>
/// Describes a package being opened and the reason why it cannot be opened.
/// </summary>
public sealed class LoadingPageModel : ModelViewBase
{
    private readonly MainViewModel _main;
    private LoadingProblem? _problem;

    internal LoadingPageModel(DocumentLoaderViewModel source, MainViewModel main)
    {
        Source = source;
        _main = main;
        source.PropertyChanged += Source_PropertyChanged;

        if (source.ErrorMessage != null)
        {
            OnFailed();
        }
    }

    public DocumentLoaderViewModel Source { get; }

    /// <summary>
    /// Is a local file being opened. Otherwise the package is downloaded from an online library.
    /// </summary>
    public bool IsFile => Path.IsPathFullyQualified(Source.Title);

    public string Name => IsFile ? Path.GetFileName(Source.Title) : Source.Title;

    public string? Folder => IsFile ? PathConverters.Directory.Convert(Source.Title, typeof(string), null, CultureInfo.CurrentUICulture) as string : null;

    public bool IsFailed => Source.ErrorMessage != null;

    /// <summary>
    /// Explanation of the problem.
    /// </summary>
    public string Reason => _problem?.Text ?? "";

    /// <summary>
    /// Original message without the file name.
    /// </summary>
    public string Details
    {
        get
        {
            var message = Source.ErrorMessage ?? "";
            var prefix = Source.Title + ": ";

            return message.StartsWith(prefix, StringComparison.Ordinal) ? message[prefix.Length..] : message;
        }
    }

    public bool HasDetails => _problem is { HasDetails: true } && Details.Length > 0;

    private void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.ErrorMessage))
        {
            OnFailed();
        }
    }

    private async void OnFailed()
    {
        OnPropertyChanged(nameof(IsFailed));

        // The file can be located on a slow network disk
        _problem = IsFile ? await Task.Run(() => LoadingProblem.Find(Source.Title)) : LoadingProblem.Download;

        OnPropertyChanged(nameof(Reason));
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(HasDetails));
    }

    /// <summary>
    /// Opens the file again in a new tab.
    /// </summary>
    public void Retry()
    {
        var path = Source.Title;
        Close();
        _main.Open.Execute(path);
    }

    /// <summary>
    /// Closes the tab. A document which is still being loaded is not shown then.
    /// </summary>
    public void Close() => Source.Close.Execute(null);

    protected override void Dispose(bool disposing)
    {
        Source.PropertyChanged -= Source_PropertyChanged;
        base.Dispose(disposing);
    }
}
