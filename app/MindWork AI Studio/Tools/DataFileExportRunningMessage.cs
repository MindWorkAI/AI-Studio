using AIStudio.Components;

namespace AIStudio.Tools;

/// <summary>
/// The notification that a file is being exported.
/// </summary>
/// <remarks>
/// It stays until the export ends, however long that takes, since a timeout would claim an end which
/// has not happened. Closing it is allowed: the export goes on all the same. An export which reports its progress
/// shows its current step there, and a button which cancels it.
/// </remarks>
/// <param name="Key">The key of the export, shared with its success notification, which replaces this one.</param>
/// <param name="FilePath">The file the export writes.</param>
/// <param name="Progress">What the export does right now, and how to cancel it; null for an export which reports neither.</param>
public readonly record struct DataFileExportRunningMessage(string Key, string FilePath, FileExportProgress? Progress = null)
{
    public void Show(ISnackbar snackbar)
    {
        var parameters = new Dictionary<string, object>
        {
            [nameof(FileExportRunningMessage.FileName)] = Path.GetFileName(this.FilePath)
        };

        if (this.Progress is { } progress)
            parameters[nameof(FileExportRunningMessage.Progress)] = progress;

        snackbar.Add<FileExportRunningMessage>(parameters, Severity.Info, config =>
        {
            config.HideIcon = true;
            config.RequireInteraction = true;
            config.HideTransitionDuration = 600;
        }, this.Key);
    }

    public void Hide(ISnackbar snackbar) => snackbar.RemoveByKey(this.Key);
}