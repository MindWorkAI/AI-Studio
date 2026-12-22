namespace AIStudio.Settings.DataModel.PreviousModels;

/// <summary>
/// The settings of the workspaces, as settings files up to version V7 store them.
/// </summary>
/// <remarks>
/// Version V8 replaced the position of the splitter, a share of the chat page, with the width of the
/// sidebar in CSS pixels, and added the choices which DataWorkspace describes, see
/// SettingsMigrations.MigrateV7ToV8.
/// </remarks>
public sealed class DataWorkspaceV7
{
    /// <summary>
    /// The chat storage behavior.
    /// </summary>
    public WorkspaceStorageBehavior StorageBehavior { get; set; } = WorkspaceStorageBehavior.STORE_CHATS_AUTOMATICALLY;

    /// <summary>
    /// The chat storage maintenance behavior.
    /// </summary>
    public WorkspaceStorageTemporaryMaintenancePolicy StorageTemporaryMaintenancePolicy { get; set; } = WorkspaceStorageTemporaryMaintenancePolicy.DELETE_OLDER_THAN_90_DAYS;

    /// <summary>
    /// The behavior used for displaying the workspace.
    /// </summary>
    public WorkspaceDisplayBehavior DisplayBehavior { get; set; } = WorkspaceDisplayBehavior.TOGGLE_SIDEBAR;

    /// <summary>
    /// Indicates whether the sidebar is currently visible.
    /// </summary>
    public bool IsSidebarVisible { get; set; } = true;

    /// <summary>
    /// The position of the splitter between the chat and the workspaces, in percent of the chat page.
    /// </summary>
    public double SplitterPosition { get; set; } = 30;
}