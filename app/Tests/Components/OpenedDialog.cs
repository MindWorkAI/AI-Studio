using AIStudio.Tests.Tools;

using Microsoft.AspNetCore.Components.Web.HtmlRendering;

using MudBlazor;

namespace AIStudio.Tests.Components;

/// <summary>
/// A dialog which a component opened in a test, see AppComponentRenderer.OpenDialog.
/// </summary>
/// <param name="dialog">What the component asked the dialog service for.</param>
/// <param name="host">What the renderer placed the dialog into.</param>
/// <param name="closed">Ends once the component went on after the dialog.</param>
/// <param name="renderAsync">Renders what the dialog shows right now.</param>
internal sealed class OpenedDialog(TestDataSourceDialog dialog, HtmlRootComponent host, Task closed, Func<Task<string>> renderAsync)
{
    public string? Title => dialog.Title;

    /// <summary>
    /// Waits until the dialog did everything it does when it opens.
    /// </summary>
    public Task WaitUntilLoadedAsync() => host.QuiescenceTask;

    /// <summary>
    /// Renders what the dialog shows right now, without its title.
    /// </summary>
    /// <remarks>
    /// Each call creates the components within the dialog anew, so those which AppComponentRenderer.Find returns last belong to the latest one.
    /// </remarks>
    /// <returns>The HTML of the dialog.</returns>
    public Task<string> RenderAsync() => renderAsync();

    /// <summary>
    /// Closes the dialog the way the Escape key does, and waits until the component went on.
    /// </summary>
    public async Task CloseAsync()
    {
        dialog.Complete(DialogResult.Cancel());
        await closed;
    }
}