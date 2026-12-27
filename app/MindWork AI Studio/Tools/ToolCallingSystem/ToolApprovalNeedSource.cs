namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Who decided whether a tool collection requires confirmation, see ToolApprovalNeedResolution.
/// </summary>
public enum ToolApprovalNeedSource
{
    /// <summary>
    /// Nobody: the kind of outbound data of its tools decides, see ToolApprovalRules.RequiresApprovalByDefault.
    /// </summary>
    DEFAULT,

    /// <summary>
    /// The organization preset it, and the user may change it.
    /// </summary>
    ORGANIZATION_DEFAULT,

    /// <summary>
    /// The user chose it in the settings of the tool.
    /// </summary>
    USER,

    /// <summary>
    /// The organization fixed it, and the user cannot change it.
    /// </summary>
    ORGANIZATION,
}