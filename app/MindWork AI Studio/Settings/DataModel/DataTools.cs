using System.Linq.Expressions;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Settings.DataModel;

public sealed class DataTools(Expression<Func<Data, DataTools>>? configSelection = null)
{
    public DataTools() : this(null)
    {
    }

    /// <summary>
    /// The settings the user entered per tool: tool ID, then field name.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> Settings { get; set; } = [];

    /// <summary>
    /// The tool collections preselected per component, see DisabledToolIds for the IDs.
    /// </summary>
    public Dictionary<string, HashSet<string>> DefaultToolIdsByComponent { get; set; } = [];

    public HashSet<string> VisibleToolSelectionComponents { get; set; } = [];

    public bool EnableTools { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.EnableTools,
        true);

    /// <summary>
    /// How many tool calls the model may make for one answer.
    /// </summary>
    /// <remarks>
    /// Read it through ToolCallLimits.MaxToolCallsOf, which keeps it within the supported range: a settings file
    /// which somebody edited may hold any number. A configuration plugin sets only a number IsValidMaxToolCalls
    /// accepts.
    /// </remarks>
    public int MaxToolCalls { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.MaxToolCalls,
        ToolSelectionRules.DEFAULT_MAX_TOOL_CALLS);

    /// <summary>
    /// Whether a number of tool calls is one an answer may be limited to.
    /// </summary>
    /// <remarks>
    /// A number of a configuration plugin outside the range is refused instead of moved into it: the slider of the
    /// tool settings would otherwise correct the stored number, which then counts as a choice of the user.
    /// </remarks>
    /// <param name="calls">The number of tool calls.</param>
    /// <returns>True between LOWEST_MAX_TOOL_CALLS and HIGHEST_MAX_TOOL_CALLS of ToolSelectionRules.</returns>
    public static bool IsValidMaxToolCalls(int calls) => calls is >= ToolSelectionRules.LOWEST_MAX_TOOL_CALLS and <= ToolSelectionRules.HIGHEST_MAX_TOOL_CALLS;

    /// <summary>
    /// Which tool calls the user confirms before they run.
    /// </summary>
    /// <remarks>
    /// Asking only for the tools which require confirmation is the default, see ToolApprovalByToolId:
    /// by default, a web search requires it, since it sends the query the AI wrote to a third party,
    /// while the search of the wiki or the data sources stays within the organization. An
    /// organization which wants every call confirmed locks this to ASK_FOR_EVERY_TOOL. See
    /// ToolApprovalRules.
    /// </remarks>
    public ToolApprovalMode ToolApprovalMode { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.ToolApprovalMode,
        ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL);

    /// <summary>
    /// Which tool collections require confirmation, as the organization decided, by the names of ToolApprovalNeed;
    /// see DisabledToolIds for the IDs.
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin fills this: the choices of the user go into UserToolApprovalByToolId, so that
    /// the organization may decide some collections and leave the others to the user. A plugin which locks the
    /// table fixes the collections it names, and only these; with AllowUserOverride, they are defaults which the
    /// user may change. A collection nobody names follows the kind of outbound data of its tools. See
    /// ToolRegistry.GetApprovalNeedResolution, and ToolApprovalNeed for why both decide this.
    /// </remarks>
    public Dictionary<string, string> ToolApprovalByToolId { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.ToolApprovalByToolId,
        new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>
    /// Which tool collections require confirmation, as the user chose in the settings of each tool, by the names of
    /// ToolApprovalNeed; see DisabledToolIds for the IDs.
    /// </summary>
    /// <remarks>
    /// The counterpart to ToolApprovalByToolId for the user, and deliberately not managed: the organization fixes
    /// single collections there, which then win over what this holds, while it leaves the rest to the user. Holds
    /// only what differs from the default, see ToolRegistry.SetApprovalNeed.
    /// </remarks>
    public Dictionary<string, string> UserToolApprovalByToolId { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether the user may allow a tool which needs confirmation for a whole chat, instead of
    /// confirming each of its calls.
    /// </summary>
    /// <remarks>
    /// An organization which wants every call confirmed switches this off. The allowance then
    /// disappears from the confirmation, an allowance given before stops counting, and assistants
    /// which run their requests out of sight can no longer use such tools at all, since nobody
    /// could confirm a single call there. See ToolApprovalRules.
    /// </remarks>
    public bool AllowApprovingToolsForWholeChat { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.AllowApprovingToolsForWholeChat,
        true);

    /// <summary>
    /// The tool collections an organization switched off.
    /// </summary>
    /// <remarks>
    /// The IDs are those of tool collections. A tool outside of a declared collection forms one of
    /// its own under its own ID, which is why the names of this and the other settings still speak
    /// of tools. The ID of a tool inside a declared collection stands for its whole collection, see
    /// ToolRegistry.GetCollectionId.
    /// </remarks>
    public HashSet<string> DisabledToolIds { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.DisabledToolIds,
        []);

    /// <summary>
    /// The tool collections the user switched off, because they never need them.
    /// </summary>
    /// <remarks>
    /// The counterpart to DisabledToolIds for the user, and deliberately not managed: switching off
    /// a tool only takes something away, which every user may do for themselves, while a tool the
    /// organization switched off stays off whatever this holds. A collection named here appears in
    /// no tool selection, and no model gets it. Selections which name it keep it, so switching the
    /// collection on again brings it back wherever it was selected. The IDs are those of tool
    /// collections, like those of DisabledToolIds.
    /// </remarks>
    public HashSet<string> UserDisabledToolIds { get; set; } = [];

    /// <summary>
    /// The minimum provider confidence per tool collection, see DisabledToolIds for the IDs.
    /// </summary>
    /// <remarks>
    /// When the ID of a collection and those of its tools carry different levels, the highest one
    /// applies, see SettingsManager.GetMinimumProviderConfidenceResolution.
    /// </remarks>
    public Dictionary<string, string> MinimumProviderConfidenceByToolId { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.MinimumProviderConfidenceByToolId,
        new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>
    /// Tool settings an organization fixed, which the user cannot change. Keys are
    /// "toolId.fieldName".
    /// </summary>
    /// <remarks>
    /// Keyed by tool and field rather than held in a property per setting, because a property per
    /// setting only works for the tools AI Studio ships. Tools defined by plugin authors are not
    /// known at compile time, yet an organization has to be able to configure them the same way.
    /// <br/><br/>
    /// A secret field travels here too, but only encrypted with the enterprise secret, in the
    /// same "ENC:v2:" or "ENC:v1:" form the providers use for their API keys. What is stored is
    /// therefore ciphertext, worthless without a secret that lives outside every deployed file. A
    /// plaintext secret is refused rather than used, and a secret is never accepted as a
    /// pre-filled default — see the tool settings service for both rules.
    /// </remarks>
    public Dictionary<string, string> LockedToolSettings { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.LockedToolSettings,
        new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>
    /// Tool settings an organization pre-filled but left changeable. Keys are "toolId.fieldName".
    /// </summary>
    /// <remarks>
    /// Applies until the user saves a value of their own, which then wins. That is the difference
    /// to the locked settings above, and the reason both exist: an organization can fix the search
    /// instance while leaving the timeouts to the user.
    /// </remarks>
    public Dictionary<string, string> DefaultToolSettings { get; set; } = ManagedConfiguration.Register(
        configSelection,
        x => x.DefaultToolSettings,
        new Dictionary<string, string>(StringComparer.Ordinal));
}
