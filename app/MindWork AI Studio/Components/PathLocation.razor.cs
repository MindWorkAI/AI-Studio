using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows where a file or a folder of AI Studio lies: a click on its path copies the path, and a button shows the place in the file manager.
/// </summary>
public partial class PathLocation : MSGComponentBase
{
    /// <summary>
    /// The localized heading above the path.
    /// </summary>
    [Parameter]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The path of the file or the folder, empty as long as it is not known yet.
    /// </summary>
    [Parameter]
    public string Path { get; set; } = string.Empty;

    [Inject]
    private RustService RustService { get; init; } = null!;

    private async Task CopyPath() => await this.RustService.CopyText2Clipboard(this.Path);
}