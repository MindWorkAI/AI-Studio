using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

public interface IToolImplementation
{
    public string ImplementationKey { get; }

    /// <summary>
    /// Describes this tool: what the model may call, which settings it needs, and where it may
    /// be used.
    /// </summary>
    /// <remarks>
    /// For a tool written in C#, the definition and the implementation are one object. Tools that
    /// arrive from elsewhere — a plugin, an assistant — get their definition from their own
    /// definition source instead, and are matched to an implementation by their implementation key.
    /// </remarks>
    public ToolDefinition GetDefinition();

    /// <summary>
    /// The function this tool offers the model in the request being prepared, or null when it has
    /// nothing to offer there.
    /// </summary>
    /// <remarks>
    /// A definition is registered once, but some tools cannot say what they offer until they know
    /// the request. Semantic Search describes the data sources of the chat, and only those the
    /// provider may search; without any of them, it has nothing to offer, and the model should not
    /// learn about a tool which can only come back empty. Most tools offer the same function every
    /// time, which is what this returns unless a tool says otherwise.<br/><br/>
    /// Asked for every request, after every check of ToolRegistry has passed, so it only decides
    /// what an allowed tool offers, never whether it is allowed. For the same reason, only the
    /// description and the parameters of what comes back are used: the function keeps the name and
    /// the strict mode it was registered with, and the definition everything else. A tool which
    /// throws is left out of the request.<br/><br/>
    /// Keep the result stable while the chat stays the same, down to the order of what it lists:
    /// the providers cache a request from its beginning, and the tools are part of that beginning.
    /// </remarks>
    /// <param name="definition">The definition as registered.</param>
    /// <param name="context">The request being prepared.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The function to offer, or null to leave the tool out of this request.</returns>
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolFunctionDefinition?>(definition.Function);

    /// <summary>
    /// The instructions this tool adds to the system prompt of the request being prepared.
    /// </summary>
    /// <remarks>
    /// Most tools always say the same, which is what this returns unless a tool says otherwise. A
    /// tool whose rules follow one of its settings words them here instead: Read Web Page tells the
    /// model whether it may choose web addresses itself, depending on its free address choice.
    /// Everything outside a request keeps reading the registered instructions, the token count
    /// below the message field among them, so those should describe the tool's default.<br/><br/>
    /// Asked the way ResolveFunctionAsync is: for every request, after every check of ToolRegistry
    /// has passed, and only when the tool has a function to offer. A tool which throws is left out
    /// of the request. Keep the result stable while the chat and the settings stay the same: the
    /// providers cache a request from its beginning, and the system prompt is that beginning.
    /// </remarks>
    /// <param name="definition">The definition as registered.</param>
    /// <param name="context">The request being prepared.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The instructions to add to the system prompt, or an empty text for none.</returns>
    public ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(definition.SystemPromptInstructions);

    public string Icon => AppIcons.TOOL;

    /// <summary>
    /// Whether this tool exists in this installation right now.
    /// </summary>
    /// <remarks>
    /// For a tool which belongs to a preview feature. While the preview is switched off, the tool
    /// appears nowhere, neither in a selection nor in the settings, and no request offers it. A
    /// selection which names it keeps it all the same, so it comes back with the preview. Asked
    /// whenever tools are listed, so it has to be cheap.
    /// </remarks>
    public bool IsAvailable => true;

    /// <summary>
    /// The arguments whose values the trace of a call masks, such as a password.
    /// </summary>
    /// <remarks>
    /// The trace stays with the chat, and so do these values otherwise. The confirmation of a call masks them as
    /// well when it lists the arguments, for a tool which does not describe its calls itself. The description of a
    /// tool, see DescribeCallAsync, may show such a value when the user needs it to decide: the request of a
    /// confirmation is never stored.
    /// </remarks>
    public IReadOnlySet<string> SensitiveTraceArgumentNames { get; }

    /// <summary>
    /// The arguments which hold the content of a file to write, of which the trace of a call keeps the length only.
    /// </summary>
    /// <remarks>
    /// The content stands in the file, and a chat which kept it as well would hold it twice, and once more for every
    /// version the model writes. Unlike a sensitive argument, it is no secret, so the user and the model learn how
    /// long it was. A later message does not show the model the content either, see ToolCallHistoryNote.
    /// </remarks>
    public IReadOnlySet<string> ContentTraceArgumentNames => NO_ARGUMENT_NAMES;

    private static readonly IReadOnlySet<string> NO_ARGUMENT_NAMES = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Who filters the result of this tool for prompt injections.
    /// </summary>
    /// <remarks>
    /// Content fetched from outside AI Studio, such as a web page, is attacker-controlled and must
    /// be filtered before a model sees it. A tool of the app which returns it filters it itself and
    /// says BY_TOOL, because only the tool knows which of its fields came from where — see the web
    /// search and read web page tools, which do so through the web page content sanitizer.<br/><br/>
    /// A tool which cannot carry this out itself, such as a tool defined by a plugin author, says
    /// BY_HOST, and the tool executor filters every text of its result for it. A tool which returns
    /// nothing from outside, such as a calculator, keeps the default NONE.
    /// </remarks>
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    /// <summary>
    /// How long one call of this tool may take, or null for no limit of its own.
    /// </summary>
    /// <remarks>
    /// A budget for the whole call, for a tool which cannot bound its own requests, such as one a
    /// plugin defines. Once the time is up, the tool executor cancels the token it handed to the call
    /// and stops waiting, even for a tool which ignores the token, and the model learns that the call
    /// failed. Waiting for the user to confirm the call, reading the settings, and the filtering of a
    /// BY_HOST result do not count.<br/><br/>
    /// A tool which streams data, such as a download, sets none: a slow but steady download would end
    /// at the limit. It bounds the pauses between its data instead, as HttpContentReader.CopyToFileWithLimitAsync
    /// does. Without a limit, a call ends with its request, or when the tool ends it, as the tools of
    /// the app do with the timeouts of their own clients. See "Time Limits" in documentation/Tools.md.
    /// </remarks>
    public TimeSpan? ExecutionTimeout => null;

    /// <summary>
    /// Where this tool sends data when it runs, beyond AI Studio and the provider of the model.
    /// </summary>
    /// <remarks>
    /// A chat which holds internal content, such as mails or passages of a data source, keeps the
    /// tools whose data goes further than their source allows from being offered and from running,
    /// see ToolSelectionRules.IsOutboundDataAllowed.
    /// A tool which says nothing counts as one which contacts addresses the model chooses, the most
    /// open kind: a tool which forgot to say, or one written by a plugin author, is kept back rather
    /// than let through.
    /// </remarks>
    public ToolOutboundData OutboundData => ToolOutboundData.MODEL_CHOSEN_ADDRESSES;

    /// <summary>
    /// Whether this tool keeps to the outbound data restriction of the chat itself.
    /// </summary>
    /// <remarks>
    /// For a tool whose kind of outbound data would be kept back, but which can tell allowed
    /// destinations from others on its own. Such a tool is offered whatever the chat demands, and
    /// it has to read ToolExecutionContext.ChatThread.RequiredOutboundDataRestriction on every call
    /// and refuse what goes too far.
    /// </remarks>
    public bool EnforcesOutboundDataRestriction => false;

    /// <summary>
    /// Whether this single call runs without confirmation, although the tool requires confirmation.
    /// </summary>
    /// <remarks>
    /// For a call which cannot carry anything out, such as an address the model was given, see ToolApprovalRules.
    /// Whether the tool requires confirmation at all follows OutboundData by default, and the user and the
    /// organization decide it per collection; a tool can only exempt single calls here, never insist on being asked,
    /// which is what ApprovalRequirement and GetCallApprovalRequirementAsync are for. Counts in the default mode
    /// only: whoever wants every call confirmed gets asked for this one as well. Asked before the call runs, with
    /// arguments nobody checked yet, so a tool which reads them here exempts no call whose arguments it cannot read.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="chatThread">The chat the call belongs to.</param>
    /// <returns>True when the call runs without confirmation.</returns>
    public bool IsCallExemptFromApproval(JsonElement arguments, ChatThread chatThread) => false;

    /// <summary>
    /// How firmly this tool insists that the user confirms its calls.
    /// </summary>
    /// <remarks>
    /// BY_MODE for most tools: the user and the organization decide how much they are asked. A tool which acts in a
    /// way nobody should allow by a setting alone asks in every mode: a search of the computer of the user, say, with
    /// ALWAYS, and a tool which only ever changes or deletes something with EVERY_CALL. ALWAYS is enough for such a
    /// tool, too, when the user can undo each of its changes in the app, as with Mark Mails. Neither the user nor the
    /// organization can switch that off. A tool whose calls differ, such as one which creates files and may also
    /// overwrite one, says ALWAYS here and raises the single call, see GetCallApprovalRequirementAsync. See
    /// ToolApprovalRequirement and ToolApprovalRules.
    /// </remarks>
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.BY_MODE;

    /// <summary>
    /// How firmly this tool insists that the user confirms this single call.
    /// </summary>
    /// <remarks>
    /// For a tool whose calls differ in what they can do: creating a file may be allowed for the whole chat, while
    /// overwriting one asks every time. Such a tool returns EVERY_CALL for the call which changes or deletes something
    /// that exists already, and its ApprovalRequirement for any other. A call can only be raised this way, never
    /// lowered, see ToolApprovalRules.StricterOf.<br/><br/>
    /// Asked only when ApprovalRequirement is ALWAYS: whoever knows the tool alone, such as the consent before a run
    /// out of sight or the tool settings, takes a tool which follows the mode for one which never insists. Read the
    /// arguments with the methods ExecuteAsync uses. For a call the tool will refuse, return its ApprovalRequirement or
    /// throw the exception of the refusal, since nothing happens then, see DescribeCallAsync. Any other exception raises
    /// the call.<br/><br/>
    /// Asked before the confirmation, and again when the user changed the call. The world may change until the call
    /// runs, e.g., somebody creates the file meanwhile, so ExecuteAsync checks again what the call would do and refuses
    /// what goes beyond ToolExecutionContext.ConfirmedRequirement.
    /// </remarks>
    /// <param name="arguments">The arguments of the call, read as for running it.</param>
    /// <param name="context">What the call would run with.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The requirement of this call.</returns>
    public ValueTask<ToolApprovalRequirement> GetCallApprovalRequirementAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(this.ApprovalRequirement);

    /// <summary>
    /// Describes what one call of this tool is about to do, for the user who confirms it.
    /// </summary>
    /// <remarks>
    /// The confirmation shows these sentences instead of the arguments, so that a user who knows nothing of the
    /// tool understands what the AI asks for, see ToolCallSentence for how they are written. Read the arguments
    /// with the same methods as ExecuteAsync, and say what the call will do with them: the values the tool
    /// actually uses, such as the number of results after the limit of the tool, or the language of the settings
    /// when the model named none. Only then can the description not tell something else than what runs.<br/><br/>
    /// A call the tool will refuse throws the exception ExecuteAsync throws, from the same method: an ArgumentException for
    /// arguments it cannot use, a FileUnreadableException for a file it does not read, a ToolExecutionBlockedException for
    /// what it does not allow. The user is then not asked, and the model reads the refusal right away, without a run. So
    /// refuse here whatever the tool can tell beforehand, except what costs much to find out, such as asking a server. The
    /// model learns the reason without anybody confirming it, so it must not tell what the call was to be confirmed for,
    /// such as the content of a file.<br/><br/>
    /// A call may name what it works on in general, such as every mail which fits a condition. When it changes or deletes
    /// something, put what fits right now into ToolCallDescription.Scope, and have ExecuteAsync keep to it, see
    /// ToolExecutionContext.ConfirmedCall: more may fit by the time the user answers.<br/><br/>
    /// A tool which describes nothing returns null, and the confirmation lists the arguments as the model sent them, with
    /// those masked which SensitiveTraceArgumentNames names. The description of a tool shows what the user needs to decide,
    /// also an argument the trace masks: the request of a confirmation is never stored.<br/><br/>
    /// Asked only when the user is about to confirm a call, never for a call which runs without asking.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed, read as for running the call.</param>
    /// <param name="context">What the call would run with.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The description, or null to list the arguments instead.</returns>
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolCallDescription?>(null);

    /// <summary>
    /// What the user may change about one call of this tool while it waits for the confirmation, such as the folder a search looks in.
    /// </summary>
    /// <remarks>
    /// The confirmation offers the change next to its buttons, see ToolCallAdjustmentKind. Once the user chose, it
    /// passes the choice to ToolCallAdjustment.ApplyAsync and shows the changed call with a new description; the loop
    /// then runs the call with the changed arguments, and the model reads which arguments it ran with, see
    /// ToolApprovalRules.ARGUMENTS_CHANGED_BY_USER. Read the arguments with the methods ExecuteAsync uses, as in
    /// DescribeCallAsync. The changed arguments must pass those methods as well: when DescribeCallAsync refuses the changed
    /// call, the call stays as it was, and the user reads why.<br/><br/>
    /// Asked only when the user is about to confirm a call. Most tools offer nothing and return null.
    /// </remarks>
    /// <param name="arguments">The arguments of the call, read as for running it. Valid only during this call: ApplyAsync keeps their text, not the element.</param>
    /// <param name="context">What the call would run with.</param>
    /// <param name="token">The cancellation token of the request, which ApplyAsync may keep.</param>
    /// <returns>What the user may change, or null when nothing.</returns>
    public ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolCallAdjustment?>(null);

    public string GetDisplayName() => TB("Tool");

    public string GetDescription() => TB("Tool description");

    /// <summary>
    /// Whether each source of the content of this tool sets the provider confidence it needs, as each data source does.
    /// </summary>
    /// <remarks>
    /// Then the minimum of the tool is only a floor below those levels, and the tool settings show the name instead of
    /// it, see PerSourceConfidence. Counts only for a tool outside a declared collection, since such a collection
    /// always shows its own minimum.
    /// </remarks>
    /// <returns>The name and an explanation for the tool settings, or null when the minimum of the tool is all there is.</returns>
    public PerSourceConfidence? GetPerSourceConfidence() => null;

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) =>
        TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) =>
        TB(fieldDefinition.Description);

    /// <summary>
    /// The value which applies while a setting is not set, as the settings dialog shows it.
    /// </summary>
    /// <remarks>
    /// The dialog shows the default of a text field as its placeholder and behind its description, restores the
    /// default of a list with a button, and names the empty entry of a choice after the option of this value, e.g.,
    /// "Default (Off)". Return the value the tool reads from an empty one, taken from the same constant, so the dialog
    /// cannot drift from what runs. Every optional choice of the app names its default, see ToolSystemInvarianceTests;
    /// null is for a choice whose empty value means something of its own, which its description then explains.
    /// </remarks>
    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => null;

    /// <summary>
    /// The heading shown above one group of settings.
    /// </summary>
    /// <remarks>
    /// The group name in the schema is an identifier, so it is not what the user should read.
    /// A tool that declares groups translates their headings here, the same way it does for
    /// its field labels.
    /// </remarks>
    public string GetSettingsGroupLabel(string groupKey) => groupKey;

    /// <summary>
    /// Links offered next to one group of settings, such as where to create an account.
    /// </summary>
    public IReadOnlyList<ToolSettingsGroupLink> GetSettingsGroupLinks(string groupKey) => [];

    /// <summary>
    /// Independently selectable areas of this tool's configuration export.
    /// </summary>
    /// <remarks>
    /// By default, each settings group is one area, including an area for ungrouped fields.
    /// Override this when the export needs a different partition. IDs must be unique and stable;
    /// labels must be translated. Areas contain schema field names, never values or secrets.
    /// Selecting an area does not implicitly include general settings or other areas, and a
    /// field hidden in the settings dialog is still exportable.
    /// </remarks>
    public IReadOnlyList<ExportableSettings> GetExportableSettings(ToolDefinition definition) => definition.SettingsSchema.Properties
            .GroupBy(property => property.Value.Group, StringComparer.Ordinal)
            .Select(group =>
            {
                var label = this.GetSettingsGroupLabel(group.Key);
                return new ExportableSettings(
                    group.Key,
                    string.IsNullOrEmpty(label) ? TB("General") : label,
                    group.Select(property => property.Key).ToList()
                );
            })
            .ToList();

    /// <summary>
    /// Whether one settings field is worth showing, given what is filled in at the moment.
    /// </summary>
    /// <remarks>
    /// For a setting that only has a meaning once something else is set, such as choosing
    /// between services while only one of them is configured. It is asked again after every
    /// change in the dialog, so a field can appear the moment it starts to matter.<br/><br/>
    /// A hidden field keeps its stored value, because hiding it is not clearing it. Two things
    /// follow from that: a required field must never be hidden, and a check on a hidden field
    /// must not be able to fail, or the user is left with a message about something they
    /// cannot see.
    /// </remarks>
    public bool IsSettingsFieldVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => true;

    /// <summary>
    /// What the user should know about their settings without any of it being wrong.
    /// </summary>
    /// <remarks>
    /// For a combination that is allowed, saveable, and does less than it looks like it does:
    /// something configured that a policy then keeps out of use, for instance. A setting that is
    /// actually wrong belongs in the configuration state instead, which is what stops the dialog
    /// from saving it.<br/><br/>
    /// Asked again after every change in the dialog, like the field visibility, so a warning
    /// appears and disappears with the value it is about.
    /// </remarks>
    public IReadOnlyList<string> GetSettingsWarnings(IReadOnlyDictionary<string, string> settingsValues) => [];

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(
        ToolDefinition definition,
        IReadOnlyDictionary<string, string> settingsValues,
        CancellationToken token = default) => Task.FromResult<ToolConfigurationState?>(null);

    public Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default);

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(IToolImplementation).Namespace, nameof(IToolImplementation));
}
