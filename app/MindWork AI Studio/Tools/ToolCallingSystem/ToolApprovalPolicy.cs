using System.Collections.Frozen;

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
/// <param name="GetCollectionId">Finds the collection of a tool, in the state of the registry the policy was read from, see ToolRegistry.GetApprovalPolicy. An allowance for the chat holds for a whole collection.</param>
public sealed record ToolApprovalPolicy(ToolApprovalMode Mode, bool MayApproveForWholeChat, Func<string, string> GetCollectionId)
{
    /// <summary>
    /// The policy of a context which says nothing about the settings.
    /// </summary>
    /// <remarks>
    /// It asks for the tools which require confirmation by default, as the default mode does, and lets no
    /// allowance for the chat count: a context which forgets the settings asks for every such call rather than
    /// letting an allowance count which the organization forbade. Without a registry, every tool forms a
    /// collection of its own.
    /// </remarks>
    public static readonly ToolApprovalPolicy DEFAULT = new(ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, false, toolId => toolId);

    /// <summary>
    /// Whether the collections require confirmation, for those whose need somebody decided, by their IDs.
    /// </summary>
    /// <remarks>
    /// A collection missing here follows the kind of outbound data of each of its tools, see
    /// ToolApprovalRules.IsApprovalRequiredForTool. Empty unless the caller says otherwise, so that a context
    /// which forgets the settings asks for what the defaults ask for.
    /// </remarks>
    public IReadOnlyDictionary<string, ToolApprovalNeed> NeedByCollectionId { get; init; } = FrozenDictionary<string, ToolApprovalNeed>.Empty;

    /// <summary>
    /// The tools which only a harness offers, see ToolActivation.HARNESS, and about which no setting asks.
    /// </summary>
    /// <remarks>
    /// Nobody sees the run of an agent, so nobody could confirm its calls. In the mode which asks for every tool, it could
    /// then neither hand in a report nor end. Empty unless the caller says otherwise, so that a context which forgets the
    /// settings asks for every tool alike.
    /// </remarks>
    public IReadOnlySet<string> HarnessToolIds { get; init; } = FrozenSet<string>.Empty;

    /// <summary>
    /// Reads the policy from the settings of the user and of the organization.
    /// </summary>
    /// <remarks>
    /// With a registry, the policy takes the collections and what somebody decided for them from one state of it, see
    /// ToolRegistry.GetApprovalPolicy: a request keeps its policy through all of its rounds, and a rebuild in the
    /// meantime, e.g., when a plugin is removed, must not move a tool into another collection for the rest of it.
    /// </remarks>
    /// <param name="settingsManager">The settings.</param>
    /// <param name="toolRegistry">The registry which knows the collections of the tools; null where there is none, so that every tool forms a collection of its own and follows its default.</param>
    /// <returns>The policy for one request.</returns>
    public static ToolApprovalPolicy From(SettingsManager settingsManager, ToolRegistry? toolRegistry) => toolRegistry?.GetApprovalPolicy() ?? Create(settingsManager, DEFAULT.GetCollectionId, DEFAULT.NeedByCollectionId, DEFAULT.HarnessToolIds);

    /// <summary>
    /// Reads the policy from the settings, with the collections and their decided needs as the caller found them.
    /// </summary>
    /// <param name="settingsManager">The settings.</param>
    /// <param name="getCollectionId">Finds the collection of a tool.</param>
    /// <param name="needByCollectionId">Whether the collections require confirmation, for those whose need somebody decided.</param>
    /// <param name="harnessToolIds">The tools which only a harness offers.</param>
    /// <returns>The policy for one request.</returns>
    internal static ToolApprovalPolicy Create(SettingsManager settingsManager, Func<string, string> getCollectionId, IReadOnlyDictionary<string, ToolApprovalNeed> needByCollectionId, IReadOnlySet<string> harnessToolIds) => new(settingsManager.ConfigurationData.Tools.ToolApprovalMode, settingsManager.ConfigurationData.Tools.AllowApprovingToolsForWholeChat, getCollectionId)
    {
        NeedByCollectionId = needByCollectionId,
        HarnessToolIds = harnessToolIds,
    };
}