using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Controls;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Creates a model of a page when the page is opened and disposes it when the page is closed.
/// </summary>
/// <remarks>
/// View models of the workspaces are shared with the original editor. Everything that exists only in this version
/// (presets, previews, filters etc.) is located in page models which extend them.
/// </remarks>
internal static class PageModel
{
    /// <summary>
    /// Starts tracking of the page.
    /// </summary>
    /// <typeparam name="TWorkspace">Type of the workspace view model.</typeparam>
    /// <typeparam name="TModel">Type of the page model.</typeparam>
    /// <param name="page">Page. Its data context is the workspace view model.</param>
    /// <param name="root">Page content. Its data context becomes the page model.</param>
    /// <param name="factory">Creates the page model.</param>
    public static void Track<TWorkspace, TModel>(Control page, Control root, Func<TWorkspace, TModel> factory)
        where TWorkspace : class
        where TModel : class, IDisposable
    {
        ICommitEditor? lastEditor = null;
        page.AddHandler(InputElement.GotFocusEvent, (_, e) => lastEditor = e.Source as ICommitEditor, RoutingStrategies.Bubble, true);

        page.AttachedToVisualTree += (_, _) =>
        {
            if (root.DataContext == null && page.DataContext is TWorkspace workspace)
            {
                root.DataContext = factory(workspace);
            }
        };

        page.DetachedFromVisualTree += (_, _) =>
        {
            // The tab can be closed while a number is being typed: a removed field does not lose the focus in the usual way
            lastEditor?.Commit();

            var model = root.DataContext as TModel;
            root.DataContext = null;
            model?.Dispose();
        };
    }
}
