using System.Globalization;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Which tool calls the user has to confirm before they run.
/// </summary>
/// <remarks>
/// The user chooses how much is asked, see DataTools.ToolApprovalMode: every call, none, or only
/// those of the tools which require confirmation, which is the default. Which tools these are, the
/// user and the organization decide per collection, see ToolRegistry.GetApprovalNeedResolution. By
/// default, a tool requires confirmation when its arguments, which the model wrote, leave for
/// somebody else: a web search engine gets the query, and a web page the model chose gets its
/// address, which can carry data out as well. Tools which stay with AI Studio or with a service
/// configured in it, such as the wiki or the data sources, do not, since whether such a service is
/// worth protecting depends on where it runs. A tool may exempt a single call which cannot carry
/// anything out, see IToolImplementation.IsCallExemptFromApproval, as Read Web Page does for an
/// address the model was given. A tool which must ask whatever the settings say states so in
/// IToolImplementation.ApprovalRequirement, which comes before everything else, and may raise a
/// single call beyond that, see IToolImplementation.GetCallApprovalRequirementAsync. No setting
/// asks about a tool which only a harness offers, see ToolApprovalPolicy.HarnessToolIds.<br/><br/>
/// The loop asks the user, see ToolCallingLoopContext.ApproveToolCallAsync. Where nobody could
/// answer, such as in a request an assistant runs out of sight, a call runs only when the user
/// allowed its collection beforehand, see ChatThread.ApprovedToolCollectionIds. An allowance for
/// the chat holds for a whole collection, except for a tool which asks in every mode, which the
/// user allows by itself, see ChatThread.ApprovedToolIds.
/// </remarks>
public static class ToolApprovalRules
{
    /// <summary>
    /// What the model reads instead of a result when the user declined a call.
    /// </summary>
    /// <remarks>
    /// The wording is tuned with care: the model has to go on with whatever else the user asked
    /// for, and must not look up the declined subject again in other words. Small changes, such as
    /// "do not call this tool again", make smaller models give up the rest of the task.
    /// </remarks>
    public const string DECLINED_BY_USER = "The user declined this tool call, so it did not run. Do not look up what it asked for again, also not in other words. Everything else the user asked for is still wanted: if parts of the request are still open, continue with them now and call the tools they need. Only when nothing is left, answer, and tell the user what is missing because of the declined call.";

    /// <summary>
    /// What the model reads before the result of a call which the user changed before it ran, with the arguments it ran with.
    /// </summary>
    /// <remarks>
    /// Without it, the model would read, say, files from a folder it never asked for, and take them for the answer to
    /// its own call. The arguments name only what the model may know, such as the label of a folder, never a full path.
    /// </remarks>
    public const string ARGUMENTS_CHANGED_BY_USER = "The user changed this tool call before it ran. It ran with these arguments instead of the ones you sent: {0}. The result below belongs to these arguments.";

    /// <summary>
    /// What the model reads instead of a result when nobody could confirm a call.
    /// </summary>
    public const string NOBODY_TO_CONFIRM = "This tool call needs the confirmation of the user, but the user cannot confirm calls in this context, so it did not run. Do not call this tool again, since it cannot run here. If parts of the user request are still open, continue with them now, with the other tools where they help. Only when nothing is left, answer, and tell the user what is missing because of this.";

    /// <summary>
    /// What the model reads instead of a result when nobody could confirm a call which its tool raised, see IToolImplementation.GetCallApprovalRequirementAsync.
    /// </summary>
    /// <remarks>
    /// Unlike after NOBODY_TO_CONFIRM, the tool itself may run: the user allowed it, only not for a call such as this one.
    /// </remarks>
    public const string NOBODY_TO_CONFIRM_THIS_CALL = "This tool call needs the confirmation of the user every time, as calls do which would change something that already exists, but the user cannot confirm calls in this context, so it did not run. Do not send this call again. The tool still runs here for calls which need no confirmation of their own, such as creating something new. If parts of the user request are still open, continue with them now. Only when nothing is left, answer, and tell the user what is missing because of this.";

    /// <summary>
    /// Puts ARGUMENTS_CHANGED_BY_USER before the result of a call which the user changed before it ran.
    /// </summary>
    /// <param name="changedArgumentsJson">The arguments the call ran with.</param>
    /// <param name="result">What the call returned to the model.</param>
    /// <returns>What the model reads as the result.</returns>
    public static string WithArgumentsChangedByUser(string changedArgumentsJson, string result) => $"{string.Format(CultureInfo.InvariantCulture, ARGUMENTS_CHANGED_BY_USER, changedArgumentsJson)}\n\n{result}";

    /// <summary>
    /// Whether the user has to confirm this call before it runs.
    /// </summary>
    /// <param name="policy">What the settings say about confirming tool calls.</param>
    /// <param name="toolId">The ID of the tool.</param>
    /// <param name="implementation">The tool.</param>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="chatThread">The chat the call belongs to.</param>
    /// <returns>True when the user has to confirm the call.</returns>
    public static bool RequiresApproval(ToolApprovalPolicy policy, string toolId, IToolImplementation implementation, JsonElement arguments, ChatThread chatThread) => AsksInEveryMode(implementation) || !policy.HarnessToolIds.Contains(toolId) && policy.Mode switch
    {
        ToolApprovalMode.ASK_FOR_EVERY_TOOL => true,
        ToolApprovalMode.NEVER_ASK => false,
        _ => IsApprovalRequiredForTool(policy, toolId, implementation) && !implementation.IsCallExemptFromApproval(arguments, chatThread),
    };

    /// <summary>
    /// Whether some calls of this tool may need confirmation.
    /// </summary>
    /// <remarks>
    /// For work which cannot ask for each call and asks once beforehand instead, see
    /// ToolRunConsentPlan.
    /// </remarks>
    /// <param name="policy">What the settings say about confirming tool calls.</param>
    /// <param name="toolId">The ID of the tool.</param>
    /// <param name="implementation">The tool.</param>
    /// <returns>True when a call of the tool may have to be confirmed.</returns>
    public static bool MayRequireApproval(ToolApprovalPolicy policy, string toolId, IToolImplementation implementation) => AsksInEveryMode(implementation) || !policy.HarnessToolIds.Contains(toolId) && policy.Mode switch
    {
        ToolApprovalMode.ASK_FOR_EVERY_TOOL => true,
        ToolApprovalMode.NEVER_ASK => false,
        _ => IsApprovalRequiredForTool(policy, toolId, implementation),
    };

    /// <summary>
    /// Whether the tool requires confirmation in the default mode: as the user or the organization decided for its
    /// collection, otherwise by the kind of its outbound data.
    /// </summary>
    /// <param name="policy">What the settings say about confirming tool calls.</param>
    /// <param name="toolId">The ID of the tool.</param>
    /// <param name="implementation">The tool.</param>
    /// <returns>True when the calls of the tool require confirmation, unless the tool exempts a single call.</returns>
    public static bool IsApprovalRequiredForTool(ToolApprovalPolicy policy, string toolId, IToolImplementation implementation) =>
        policy.NeedByCollectionId.TryGetValue(policy.GetCollectionId(toolId), out var need)
            ? need is ToolApprovalNeed.REQUIRED
            : RequiresApprovalByDefault(implementation.OutboundData);

    /// <summary>
    /// Whether a tool with this kind of outbound data requires confirmation when nobody decided otherwise.
    /// </summary>
    /// <param name="outboundData">Where the arguments of the tool go.</param>
    /// <returns>True when its calls need confirmation by default.</returns>
    public static bool RequiresApprovalByDefault(ToolOutboundData outboundData) => outboundData is ToolOutboundData.THIRD_PARTY_QUERIES or ToolOutboundData.MODEL_CHOSEN_ADDRESSES;

    /// <summary>
    /// Whether the user may allow this tool for the rest of the chat, and whether such an allowance counts.
    /// </summary>
    /// <remarks>
    /// The same holds for an allowance given once before an assistant runs the tool out of sight, which the
    /// assistant keeps in the same place, see ChatThread.ApprovedToolCollectionIds. The organization may
    /// forbid both, and a tool which asks for every single call never permits them.
    /// </remarks>
    /// <param name="policy">What the settings say about confirming tool calls.</param>
    /// <param name="implementation">The tool.</param>
    /// <returns>True when an allowance for the whole chat counts for this tool.</returns>
    public static bool MayApproveForWholeChat(ToolApprovalPolicy policy, IToolImplementation implementation) => MayApproveForWholeChat(policy, implementation.ApprovalRequirement);

    /// <summary>
    /// Whether an allowance for the rest of the chat counts for a call with this requirement, see ToolExecutor.GetCallApprovalRequirementAsync.
    /// </summary>
    /// <param name="policy">What the settings say about confirming tool calls.</param>
    /// <param name="requirement">The requirement of the call.</param>
    /// <returns>True when an allowance for the whole chat counts for this call.</returns>
    public static bool MayApproveForWholeChat(ToolApprovalPolicy policy, ToolApprovalRequirement requirement) => policy.MayApproveForWholeChat && requirement is not ToolApprovalRequirement.EVERY_CALL;

    /// <summary>
    /// The stricter one of two requirements, so that a single call can raise the requirement of its tool but never lower it.
    /// </summary>
    /// <param name="first">One requirement.</param>
    /// <param name="second">The other requirement.</param>
    /// <returns>The stricter requirement.</returns>
    public static ToolApprovalRequirement StricterOf(ToolApprovalRequirement first, ToolApprovalRequirement second) => first > second ? first : second;

    /// <summary>
    /// Whether the tool asks whatever the user and the organization chose, see IToolImplementation.ApprovalRequirement.
    /// </summary>
    /// <param name="implementation">The tool.</param>
    /// <returns>True when neither the mode nor the need of its collection can spare the question.</returns>
    public static bool AsksInEveryMode(IToolImplementation implementation) => implementation.ApprovalRequirement is ToolApprovalRequirement.ALWAYS or ToolApprovalRequirement.EVERY_CALL;
}