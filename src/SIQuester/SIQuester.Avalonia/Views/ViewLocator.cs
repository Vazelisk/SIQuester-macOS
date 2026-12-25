using Avalonia.Controls;
using Avalonia.Controls.Templates;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Workspaces.Dialogs;

namespace SIQuester.Mac.Views;

/// <summary>
/// Creates views for workspaces and document dialogs.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private static readonly Dictionary<Type, Func<Control>> Views = new()
    {
        [typeof(QDocument)] = () => new DocumentView(),
        [typeof(DocumentLoaderViewModel)] = () => new DocumentLoaderView(),
        [typeof(NewViewModel)] = () => new NewView(),
        [typeof(SettingsViewModel)] = () => new SettingsView(),
        [typeof(AboutViewModel)] = () => new AboutView(),
        [typeof(SearchFolderViewModel)] = () => new SearchFolderView(),
        [typeof(ImportTextViewModel)] = () => new ImportTextView(),
        [typeof(ImportDBStorageViewModel)] = () => new ImportDBStorageView(),
        [typeof(ImportSIStorageViewModel)] = () => new ImportSIStorageView(),
        [typeof(ExportViewModel)] = () => new ExportView(),
        [typeof(SelectThemesViewModel)] = () => new SelectThemesView(),
        [typeof(QuestionPlayViewModel)] = () => new QuestionPlayView(),
    };

    /// <summary>
    /// Registers a view for a view model that exists only in the macOS version.
    /// </summary>
    internal static void Register<TViewModel>(Func<Control> factory) => Views[typeof(TViewModel)] = factory;

    public bool Match(object? data) => data != null && Views.ContainsKey(data.GetType());

    public Control? Build(object? param) =>
        param != null && Views.TryGetValue(param.GetType(), out var factory)
            ? factory()
            : new TextBlock { Text = param?.ToString() };
}
