using AIStudio.Provider;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

public static class ToolSelectionRules
{
    public const int MAX_TOOL_CALLS = 15;
    public const int MAX_TOOL_RESULT_CHARACTERS = 300_000;
    public const string WEB_SEARCH_TOOL_ID = "web_search";
    public const string READ_WEB_PAGE_TOOL_ID = "read_web_page";
    public const string SEARCH_CONFLUENCE_TOOL_ID = "search_confluence";
    public const string SEMANTIC_SEARCH_TOOL_ID = "semantic_search";
    public const string ASK_ABOUT_ATTACHED_IMAGE_TOOL_ID = "ask_about_attached_image";
    public const string SEARCH_MAILS_TOOL_ID = "search_mails";
    public const string READ_MAIL_TOOL_ID = "read_mail";
    public const string COUNT_MAILS_TOOL_ID = "count_mails";
    public const string MAILBOXES_COLLECTION_ID = "mailboxes";
    public const string CALCULATE_TOOL_ID = "calculate";
    public const string COMPUTE_SYMBOLICALLY_TOOL_ID = "compute_symbolically";
    public const string MATHEMATICS_COLLECTION_ID = "mathematics";
    public const string FIND_FILES_TOOL_ID = "find_files";
    public const string GET_FILE_OUTLINE_TOOL_ID = "get_file_outline";
    public const string READ_FILE_TOOL_ID = "read_file";
    public const string SEARCH_IN_FILE_TOOL_ID = "search_in_file";
    public const string READ_IMAGE_TOOL_ID = "read_image";
    public const string TRANSCRIBE_MEDIA_TOOL_ID = "transcribe_media";
    public const string FILES_COLLECTION_ID = "files";

    public static string GetMaxToolCallsFinalResponseInstruction() => $"The maximum of {MAX_TOOL_CALLS} tool calls has been reached. No more tools are available. Provide the best possible final answer to the user based on the tool results already available.";

    public static string GetMaxToolResultCharactersFinalResponseInstruction() => $"The maximum total of {MAX_TOOL_RESULT_CHARACTERS} characters across tool call results has been exceeded. Do not make any more tool calls. Provide the best possible final answer to the user based on the tool results already available.";

    public static string? GetToolCallsUnavailableInstruction(int toolCallCount, long toolResultCharacterCount)
    {
        if (toolResultCharacterCount > MAX_TOOL_RESULT_CHARACTERS)
            return GetMaxToolResultCharactersFinalResponseInstruction();

        return toolCallCount >= MAX_TOOL_CALLS
            ? GetMaxToolCallsFinalResponseInstruction()
            : null;
    }

    /// <summary>
    /// The tools whose usage policy goes into the system prompt.
    /// </summary>
    /// <remarks>
    /// A tool without instructions is offered all the same, but adds nothing to the system prompt,
    /// unless its collection has instructions, see ToolCollectionPrompt. BuildToolPolicyPrompt writes
    /// the policy of exactly these tools, and the system prompt names them as the source of that
    /// part, so the two cannot disagree about which tools take part.
    /// </remarks>
    /// <param name="definitions">The tools a request offers.</param>
    /// <returns>The tools with instructions of their own or of their collection, in the order given.</returns>
    public static IReadOnlyList<ToolDefinition> GetInstructedTools(IEnumerable<ToolDefinition> definitions) => definitions
        .Where(x => !string.IsNullOrWhiteSpace(x.SystemPromptInstructions) || GetCollectionPrompt(x) is not null)
        .ToList();

    /// <summary>
    /// Writes the usage policy of the tools a request offers, for the system prompt.
    /// </summary>
    /// <remarks>
    /// Each tool gets a section of its own. A collection with instructions gets one more, once, where
    /// its first tool would stand, and the sections of its tools follow it in the order of the
    /// collection. The text depends on nothing but the definitions and their order, so the same tools
    /// write the same text, and the prompt cache of a provider keeps working.
    /// </remarks>
    /// <param name="definitions">The tools a request offers.</param>
    /// <returns>The policy, or an empty string when no tool has instructions.</returns>
    public static string BuildToolPolicyPrompt(IEnumerable<ToolDefinition> definitions)
    {
        var instructedTools = GetInstructedTools(definitions);
        var allSections = new List<string>(instructedTools.Count);
        var writtenCollectionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tool in instructedTools)
        {
            if (GetCollectionPrompt(tool) is not { } collectionPrompt)
            {
                allSections.Add(GetPolicySection(tool));
                continue;
            }

            if (!writtenCollectionIds.Add(collectionPrompt.CollectionId))
                continue;

            allSections.Add($"## Tool collection `{collectionPrompt.CollectionId}`\n{collectionPrompt.Instructions.Trim()}");
            allSections.AddRange(instructedTools
                .Where(member => GetCollectionPrompt(member)?.CollectionId == collectionPrompt.CollectionId && !string.IsNullOrWhiteSpace(member.SystemPromptInstructions))
                .OrderBy(member => GetPositionInCollection(collectionPrompt, member))
                .Select(GetPolicySection));
        }

        var policySections = allSections.Distinct(StringComparer.Ordinal).ToList();
        if (policySections.Count == 0)
            return string.Empty;

        var toolPolicyPrompt = $"""
                            # Tool usage instructions:
                            You have multiple tools available. Each tool has a different purpose and usage policy. Choose wisely and if you are not sure, always ask the user for clarification. You must follow the usage policy of each tool to ensure accurate and reliable results. Here are the usage policies for each tool:

                            {string.Join("\n\n", policySections)}
                            """;

        return toolPolicyPrompt;
    }

    private static string GetPolicySection(ToolDefinition tool) => $"## Tool `{tool.Function.Name}`\n{tool.SystemPromptInstructions.Trim()}";

    /// <summary>
    /// The instructions of the tool's collection, or null when it has none worth a section.
    /// </summary>
    private static ToolCollectionPrompt? GetCollectionPrompt(ToolDefinition tool) => tool.CollectionPrompt is { } collectionPrompt && !string.IsNullOrWhiteSpace(collectionPrompt.Instructions) ? collectionPrompt : null;

    /// <summary>
    /// Where the tool stands in its collection; a tool the collection does not list comes last.
    /// </summary>
    private static int GetPositionInCollection(ToolCollectionPrompt collectionPrompt, ToolDefinition tool)
    {
        var position = collectionPrompt.ToolIds.ToList().IndexOf(tool.Id);
        return position < 0 ? int.MaxValue : position;
    }

    public static bool IsProviderConfidenceAllowed(ConfidenceLevel providerConfidence, ConfidenceLevel minimumToolConfidence) =>
        minimumToolConfidence is ConfidenceLevel.NONE || providerConfidence >= minimumToolConfidence;

    /// <summary>
    /// Whether a provider may get what a tool returns.
    /// </summary>
    /// <param name="isTrustedProvider">Whether the provider may get data which is meant for self-hosted providers only, see DataSourceSecurityTrustExtensions.IsTrustedForDataSourceSecurityChecks.</param>
    /// <param name="implementation">The tool.</param>
    /// <returns>True when the tool may be offered to the provider.</returns>
    public static bool IsDataSecurityAllowed(bool isTrustedProvider, IToolImplementation implementation) => isTrustedProvider || implementation.ResultDataSecurity is not DataSourceSecurity.SELF_HOSTED;

    /// <summary>
    /// Whether an entry of the catalog has a tool left whose results a provider may get.
    /// </summary>
    /// <param name="isTrustedProvider">Whether the provider may get data which is meant for self-hosted providers only.</param>
    /// <param name="item">The entry of the catalog.</param>
    /// <returns>True when at least one tool of the entry may be offered to the provider.</returns>
    public static bool IsDataSecurityAllowed(bool isTrustedProvider, ToolCatalogItem item) => item.Tools.Any(tool => IsDataSecurityAllowed(isTrustedProvider, tool.Implementation));

    /// <summary>
    /// Whether a tool may run in a chat with this outbound data restriction.
    /// </summary>
    /// <remarks>
    /// Services configured in AI Studio stay allowed on every level. Below UNRESTRICTED, both
    /// queries to third parties and addresses the model chooses are kept back, unless the tool
    /// keeps to the restriction itself. That is why both stricter levels decide alike here: they
    /// differ only in what such a tool lets through. A level this version does not know is treated
    /// like a strict one.
    /// </remarks>
    /// <param name="restriction">Where the chat may still send data.</param>
    /// <param name="implementation">The tool.</param>
    /// <returns>True when the tool may run.</returns>
    public static bool IsOutboundDataAllowed(OutboundDataRestriction restriction, IToolImplementation implementation) =>
        restriction is OutboundDataRestriction.UNRESTRICTED ||
        implementation.OutboundData is ToolOutboundData.NONE or ToolOutboundData.CONFIGURED_SERVICE ||
        implementation.EnforcesOutboundDataRestriction;

    /// <summary>
    /// Whether an entry of the catalog has a tool left which may run in a chat with this outbound data restriction.
    /// </summary>
    /// <remarks>
    /// Only when the restriction keeps every tool of a collection back is there nothing left to
    /// select. Should it keep back some of them, the others still run, and the request leaves out
    /// the rest on its own.
    /// </remarks>
    /// <param name="restriction">Where the chat may still send data.</param>
    /// <param name="item">The entry of the catalog.</param>
    /// <returns>True when at least one tool of the entry may run.</returns>
    public static bool IsOutboundDataAllowed(OutboundDataRestriction restriction, ToolCatalogItem item) =>
        item.Tools.Any(tool => IsOutboundDataAllowed(restriction, tool.Implementation));

    /// <summary>
    /// Whether the user can select an entry of the catalog right now.
    /// </summary>
    /// <remarks>
    /// The tool selection shows the entries this denies apart from the others, together with the
    /// reason, so the answer has to cover everything that lies with the entry itself: it must not be
    /// switched off, its settings must be complete, the provider must have the confidence it needs and
    /// be allowed to get what one of its tools returns, and the outbound data restriction of the chat
    /// must leave one of its tools. What applies to all entries alike, such as a running response or a
    /// model without tools, stays with the caller.
    /// </remarks>
    /// <param name="item">The entry of the catalog.</param>
    /// <param name="providerConfidence">The confidence of the selected provider.</param>
    /// <param name="isTrustedProvider">Whether the provider may get data which is meant for self-hosted providers only.</param>
    /// <param name="restriction">Where the chat may still send data.</param>
    /// <returns>True when the entry can be selected.</returns>
    public static bool IsSelectable(ToolCatalogItem item, ConfidenceLevel providerConfidence, bool isTrustedProvider, OutboundDataRestriction restriction) =>
        item.IsActive &&
        item.ConfigurationState.IsConfigured &&
        IsProviderConfidenceAllowed(providerConfidence, item.MinimumProviderConfidence) &&
        IsDataSecurityAllowed(isTrustedProvider, item) &&
        IsOutboundDataAllowed(restriction, item);
}
