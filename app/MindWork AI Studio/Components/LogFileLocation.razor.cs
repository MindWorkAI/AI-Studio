using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows where a log file lies: a click on its path copies the path, and a button shows the file in the file manager.
/// </summary>
public partial class LogFileLocation : MSGComponentBase
{
    /// <summary>
    /// The localized heading above the path.
    /// </summary>
    [Parameter]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The path of the log file, empty as long as it is not known yet.
    /// </summary>
    [Parameter]
    public string Path { get; set; } = string.Empty;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private ILogger<LogFileLocation> Logger { get; init; } = null!;

    private async Task CopyPath() => await this.RustService.CopyText2Clipboard(this.Path);

    private async Task OpenInFileManager()
    {
        OpenPathResponse response;
        try
        {
            response = await this.RustService.TryOpenPathInRuntimeFileManager(this.Path);
        }
        catch (Exception e)
        {
            this.Logger.LogWarning(e, "Could not open the log file location in the file manager.");
            await this.MessageBus.SendError(new(AppIcons.FOLDER_OPEN, T("Could not open the log file location.")));
            return;
        }

        if (response.Success)
        {
            await this.MessageBus.SendSuccess(new(AppIcons.FOLDER_OPEN, T("Opened the log file location.")));
            return;
        }

        var issue = string.IsNullOrWhiteSpace(response.Issue) ? T("Unknown error") : response.Issue;
        await this.MessageBus.SendError(new(AppIcons.FOLDER_OPEN, string.Format(T("Could not open the log file location: {0}"), issue)));
    }
}