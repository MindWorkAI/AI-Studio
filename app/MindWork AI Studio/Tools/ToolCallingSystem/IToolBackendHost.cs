namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A tool which asks several services, such as databases, each with a group of its own in the settings.
/// </summary>
/// <remarks>
/// The settings dialog then shows a switch in the header of such a group instead of a choice among its fields, see
/// ToolBackendHeader. A tool implements this next to IToolImplementation. Tools which share their settings answer alike,
/// since the dialog asks the first of them which declares the group.
/// </remarks>
public interface IToolBackendHost
{
    /// <summary>
    /// Finds the service whose settings a group holds.
    /// </summary>
    /// <param name="groupKey">The group, see ToolSettingsFieldDefinition.Group.</param>
    /// <returns>The service, or null when the group belongs to none.</returns>
    public ToolBackend? FindBackend(string groupKey);
}