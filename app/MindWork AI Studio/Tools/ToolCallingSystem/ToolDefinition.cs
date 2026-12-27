using AIStudio.Provider;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a tool is: what the model may call, which settings it needs, and where it may be used.
/// </summary>
/// <remarks>
/// A record, so that the registry can hand out a definition whose function a tool tailored to one
/// request while everything else stays as registered, see IToolImplementation.ResolveFunctionAsync.
/// </remarks>
public sealed record ToolDefinition
{
    public int SchemaVersion { get; init; } = 1;

    public string Id { get; init; } = string.Empty;

    public string ImplementationKey { get; init; } = string.Empty;

    public ToolVisibilityDefinition VisibleIn { get; init; } = new();

    /// <summary>
    /// Whether the tool waits to be selected, or offers itself whenever the chat calls for it.
    /// </summary>
    public ToolActivation Activation { get; init; } = ToolActivation.SELECTION;

    public ToolSettingsSchema SettingsSchema { get; init; } = new();

    /// <summary>
    /// The ID under which the settings of this tool are kept, or empty to keep them under the tool's own ID.
    /// </summary>
    /// <remarks>
    /// Tools which reach the same service, such as the tools of one connection of a plugin, share
    /// their settings by naming the same owner: the user enters an address or a password once, and
    /// an organization addresses it once, as "ownerId.fieldName". Read it through
    /// ToolSettingsService.GetSettingsOwnerId, which stands in the tool's own ID for an empty one.<br/><br/>
    /// Only tools of one source may share an owner, see ToolRegistry: otherwise a plugin could read
    /// the API key of a tool of the app by naming that tool as its owner.<br/><br/>
    /// An owner consists of 1 to 64 ASCII letters, digits, underscores, or hyphens, and so does the
    /// ID of a tool which names none: with a dot or a colon, it could build the key of a field of
    /// another owner, see ToolSettingsService.IsValidSettingsOwnerId. The registry leaves out a tool
    /// which breaks the rule.
    /// </remarks>
    public string SettingsOwnerId { get; init; } = string.Empty;

    public string SystemPromptInstructions { get; init; } = string.Empty;

    /// <summary>
    /// The part of the instructions which the model needs while it has not loaded the tool, or empty when there is none.
    /// </summary>
    /// <remarks>
    /// With the tool search, the instructions reach the model only together with the tool. That is early enough for a
    /// tool the model misses, such as one which reads files. It is too late for a tool whose work the model believes it
    /// can do on its own: it computes in its head, and never searches for the tool which would have told it not to.
    /// Such a tool says here when to use it, in one or two sentences, since they cost context in every request which
    /// searches its tools. They repeat the beginning of the instructions word for word, so share a constant.
    /// </remarks>
    public string RuleBeforeLoading { get; init; } = string.Empty;

    /// <summary>
    /// Of the tool search: the tools which the model did not load yet, but whose rule it has to know.
    /// </summary>
    /// <remarks>
    /// Only the registry sets this, for one request, see AnnounceForLoading. The system prompt holds their rules in the
    /// place of their instructions, see ToolSelectionRules.GetInstructedTools. They travel with the search, because
    /// whoever writes, shows, or counts the system prompt starts from the tools the request brings along, and these are
    /// none of them.
    /// </remarks>
    public IReadOnlyList<ToolDefinition> AnnouncedTools { get; init; } = [];

    /// <summary>
    /// The instructions of the tool's collection, or null when the tool belongs to no collection with instructions.
    /// </summary>
    /// <remarks>
    /// Only the registry sets this, see ToolCollectionPrompt. It travels with the definition because
    /// the system prompt is written from the definitions a request offers, and the token count from
    /// the registered ones, and neither of them knows the registry.
    /// </remarks>
    public ToolCollectionPrompt? CollectionPrompt { get; init; }

    /// <summary>
    /// The lowest provider confidence this tool may be used with, unless an administrator or the
    /// user says otherwise.
    /// </summary>
    /// <remarks>
    /// Belongs to the tool, because only the tool knows what it exposes: a web search sends the
    /// user's question to a search engine, so it asks for more trust than a calculator would. A tool
    /// in a declared collection leaves this to the collection, whose minimum applies instead, see
    /// ToolCollectionDefinition.MinimumProviderConfidence.
    /// </remarks>
    public ConfidenceLevel MinimumProviderConfidence { get; init; } = ConfidenceLevel.NONE;

    public ToolFunctionDefinition Function { get; init; } = new();

    /// <summary>
    /// This tool as the system prompt announces it while the model has not loaded it: with its rule instead of its instructions.
    /// </summary>
    /// <returns>The definition, or null when the tool has no such rule.</returns>
    public ToolDefinition? AnnounceForLoading() => string.IsNullOrWhiteSpace(this.RuleBeforeLoading)
        ? null
        : this with { SystemPromptInstructions = $"{this.RuleBeforeLoading.Trim()} This tool is not loaded yet: load it first.", CollectionPrompt = null };
}