using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the settings say about confirming tool calls, read once per request.
/// </summary>
/// <remarks>
/// Every provider which runs the tool calling loop reads the same settings, so they are read here, in one
/// place, and travel with the request in ToolCallingLoopContext.ToolApproval. See ToolApprovalRules.
/// </remarks>
/// <param name="Mode">How much the user wants to be asked, see DataTools.ToolApprovalMode.</param>
/// <param name="MayApproveForWholeChat">Whether the user may allow a tool for the rest of a chat, or for a whole run of an assistant, see DataTools.AllowApprovingToolsForWholeChat.</param>
/// <param name="GetCollectionId">Finds the collection of a tool, see ToolRegistry.GetCollectionId. An allowance for the chat holds for a whole collection.</param>
public sealed record ToolApprovalPolicy(ToolApprovalMode Mode, bool MayApproveForWholeChat, Func<string, string> GetCollectionId)
{
    /// <summary>
    /// The policy of a context which says nothing about the settings.
    /// </summary>
    /// <remarks>
    /// It asks for the critical calls, as the default mode does, and lets no allowance for the chat count: a
    /// context which forgets the settings asks for every critical call rather than letting an allowance count
    /// which the organization forbade. Without a registry, every tool forms a collection of its own.
    /// </remarks>
    public static readonly ToolApprovalPolicy DEFAULT = new(ToolApprovalMode.ASK_FOR_CRITICAL_TOOLS, false, toolId => toolId);

    /// <summary>
    /// Reads the policy from the settings of the user and of the organization.
    /// </summary>
    /// <param name="settingsManager">The settings.</param>
    /// <param name="toolRegistry">The registry which knows the collections of the tools; null where there is none, so that every tool forms a collection of its own.</param>
    /// <returns>The policy for one request.</returns>
    public static ToolApprovalPolicy From(SettingsManager settingsManager, ToolRegistry? toolRegistry) => new(
        settingsManager.ConfigurationData.Tools.ToolApprovalMode,
        settingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat,
        toolRegistry is null ? DEFAULT.GetCollectionId : toolRegistry.GetCollectionId);
}