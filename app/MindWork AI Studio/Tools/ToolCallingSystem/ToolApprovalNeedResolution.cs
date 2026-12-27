using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Whether a tool collection requires confirmation, and who decided it, see ToolApprovalNeeds.Resolve.
/// </summary>
/// <param name="Need">Whether its calls require confirmation.</param>
/// <param name="Source">Who decided it.</param>
public readonly record struct ToolApprovalNeedResolution(ToolApprovalNeed Need, ToolApprovalNeedSource Source)
{
    /// <summary>
    /// Whether the organization fixed it, so that the user cannot change it.
    /// </summary>
    public bool IsLocked => this.Source is ToolApprovalNeedSource.ORGANIZATION;
}