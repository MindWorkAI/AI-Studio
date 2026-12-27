using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lets the user pause and resume the updates of a data source in its dialog, and explains what that means.
/// </summary>
/// <remarks>
/// The same switch for local files, folders, and mailboxes, so that the three dialogs cannot drift
/// apart. Only the explanation differs, since a folder is watched, while a mailbox is synced.
/// </remarks>
public partial class DataSourceUpdatesPauseSwitch : MSGComponentBase
{
    /// <summary>
    /// Since when the updates are paused, or null while they run.
    /// </summary>
    [Parameter]
    public DateTimeOffset? PausedSinceUtc { get; set; }

    [Parameter]
    public EventCallback<DateTimeOffset?> PausedSinceUtcChanged { get; set; }

    /// <summary>
    /// Since when the updates are paused as the settings store it, so that switching back and forth
    /// in the dialog keeps the time the user paused them first.
    /// </summary>
    [Parameter]
    public DateTimeOffset? StoredPausedSinceUtc { get; set; }

    /// <summary>
    /// What pausing means for this kind of data source.
    /// </summary>
    [Parameter]
    public string Explanation { get; set; } = string.Empty;

    private Task PausedChanged(bool paused) => this.PausedSinceUtcChanged.InvokeAsync(DataSourceEditing.GetUpdatesPausedSince(this.StoredPausedSinceUtc, paused));
}