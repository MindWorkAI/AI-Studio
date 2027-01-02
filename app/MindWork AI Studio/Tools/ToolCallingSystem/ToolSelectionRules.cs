using System.Collections.Frozen;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem.Harness;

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
    public const string CHECK_MAIL_TRUST_TOOL_ID = "check_mail_trust";
    public const string COUNT_MAILS_TOOL_ID = "count_mails";
    public const string LIST_MAIL_FOLDERS_TOOL_ID = "list_mail_folders";
    public const string MAILBOXES_COLLECTION_ID = "mailboxes";
    public const string MARK_MAILS_TOOL_ID = "mark_mails";
    public const string MOVE_MAILS_TOOL_ID = "move_mails";
    public const string DELETE_MAILS_TOOL_ID = "delete_mails";
    public const string CREATE_MAIL_FOLDER_TOOL_ID = "create_mail_folder";
    public const string RENAME_MAIL_FOLDER_TOOL_ID = "rename_mail_folder";
    public const string MAILBOX_CHANGES_COLLECTION_ID = "mailbox_changes";
    public const string CALCULATE_TOOL_ID = "calculate";
    public const string COMPUTE_SYMBOLICALLY_TOOL_ID = "compute_symbolically";
    public const string LINEAR_ALGEBRA_TOOL_ID = "linear_algebra";
    public const string LOOK_UP_FORMULA_TOOL_ID = "look_up_formula";
    public const string MATHEMATICS_COLLECTION_ID = "mathematics";
    public const string FINANCIAL_MATHEMATICS_TOOL_ID = "financial_mathematics";
    public const string AMORTIZATION_SCHEDULE_TOOL_ID = "amortization_schedule";
    public const string DEPRECIATION_SCHEDULE_TOOL_ID = "depreciation_schedule";
    public const string BUSINESS_MATHEMATICS_COLLECTION_ID = "business_mathematics";
    public const string RENDER_CHART_TOOL_ID = "render_chart";
    public const string FIND_FILES_TOOL_ID = "find_files";
    public const string GET_FILE_OUTLINE_TOOL_ID = "get_file_outline";
    public const string READ_FILE_TOOL_ID = "read_file";
    public const string SEARCH_IN_FILE_TOOL_ID = "search_in_file";
    public const string READ_IMAGE_TOOL_ID = "read_image";
    public const string TRANSCRIBE_MEDIA_TOOL_ID = "transcribe_media";
    public const string FILES_COLLECTION_ID = "files";
    public const string WRITE_FILE_TOOL_ID = "write_file";
    public const string CREATE_DOCUMENT_TOOL_ID = "create_document";
    public const string CREATE_TABLE_TOOL_ID = "create_table";
    public const string CREATE_FILES_COLLECTION_ID = "create_files";
    public const string DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID = "describe_document_template";
    public const string READ_RESULT_TOOL_ID = "read_result";
    public const string SHOW_RESULT_TOOL_ID = "show_result";
    public const string SEARCH_LITERATURE_TOOL_ID = "search_literature";
    public const string READ_PAPER_TOOL_ID = "read_paper";
    public const string SCIENTIFIC_LITERATURE_COLLECTION_ID = "scientific_literature";
    public const string SEARCH_TOOLS_TOOL_ID = "search_tools";
    public const string READ_MATERIAL_TOOL_ID = "read_material";
    public const string LIST_MATERIALS_TOOL_ID = "list_materials";
    public const string SUBMIT_PLAN_TOOL_ID = "submit_plan";
    public const string SUBMIT_REPORT_TOOL_ID = "submit_report";
    public const string DELEGATE_TASKS_TOOL_ID = "delegate_tasks";
    public const string UPDATE_PLAN_STEP_TOOL_ID = "update_plan_step";
    public const string ASK_USER_TOOL_ID = "ask_user";

    /// <summary>
    /// The tools which store long results with the chat, see CalculationResultStore.
    /// </summary>
    /// <remarks>
    /// Next to each of them, the request offers the tools which work with what they stored, see TOOLS_USING_STORED_RESULTS.
    /// </remarks>
    public static readonly IReadOnlyList<string> TOOLS_STORING_RESULTS = [LINEAR_ALGEBRA_TOOL_ID, AMORTIZATION_SCHEDULE_TOOL_ID, DEPRECIATION_SCHEDULE_TOOL_ID];

    /// <summary>
    /// The tools which offer themselves for the stored results of a chat: Read Result looks into them for the model, and
    /// Show Result shows them to the user again.
    /// </summary>
    public static readonly IReadOnlyList<string> TOOLS_USING_STORED_RESULTS = [READ_RESULT_TOOL_ID, SHOW_RESULT_TOOL_ID];

    /// <summary>
    /// The tools which bring another one along when somebody selects them, because they do half their work without it.
    /// </summary>
    /// <remarks>
    /// Search Confluence only finds pages, which Read Web Page opens. Create Table writes the numbers of a table, which
    /// a model gets wrong when it works them out in its head, so the Mathematics tools come along to compute them. They
    /// come along with the Business Mathematics tools as well, which leave every single formula to them. The
    /// tools which change mails need Search Mails, without which the model knows no mail, and those which change folders need
    /// List Mail Folders, without which it knows no folder. The collection of the other tool is selected as a whole.
    /// No tool brings one along which brings yet another one, see ToolRegistry.NormalizeSelection.
    /// </remarks>
    public static readonly FrozenDictionary<string, string> COMPANION_TOOL_IDS = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [SEARCH_CONFLUENCE_TOOL_ID] = READ_WEB_PAGE_TOOL_ID,
        [CREATE_TABLE_TOOL_ID] = CALCULATE_TOOL_ID,
        [FINANCIAL_MATHEMATICS_TOOL_ID] = CALCULATE_TOOL_ID,
        [AMORTIZATION_SCHEDULE_TOOL_ID] = CALCULATE_TOOL_ID,
        [DEPRECIATION_SCHEDULE_TOOL_ID] = CALCULATE_TOOL_ID,
        [MARK_MAILS_TOOL_ID] = SEARCH_MAILS_TOOL_ID,
        [MOVE_MAILS_TOOL_ID] = SEARCH_MAILS_TOOL_ID,
        [DELETE_MAILS_TOOL_ID] = SEARCH_MAILS_TOOL_ID,
        [CREATE_MAIL_FOLDER_TOOL_ID] = LIST_MAIL_FOLDERS_TOOL_ID,
        [RENAME_MAIL_FOLDER_TOOL_ID] = LIST_MAIL_FOLDERS_TOOL_ID,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The collections which are protected along with another one, by their own ID.
    /// </summary>
    /// <remarks>
    /// Whoever keeps the AI out of the mailboxes means changing them as well. The tools which change mails pick them by
    /// conditions, so they would work without Search Mails, and a configuration written before they existed names only
    /// the mailboxes. Hence an organization which switches the mailboxes off switches changing them off, too, and changing
    /// them always needs the provider confidence which reading them needs: one setting for both, so the two cannot drift
    /// apart. The other way round, an organization may switch off changing the mailboxes alone. Unlike COMPANION_TOOL_IDS,
    /// this is not about what a tool needs: Create Table goes on without the Mathematics tools.
    /// </remarks>
    public static readonly FrozenDictionary<string, string> COLLECTIONS_PROTECTED_ALONG = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [MAILBOX_CHANGES_COLLECTION_ID] = MAILBOXES_COLLECTION_ID,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The tools which offer themselves only next to another one, by the ID of that other tool.
    /// </summary>
    /// <remarks>
    /// Nobody selects them, so COMPANION_TOOL_IDS cannot name them. When the model searches its tools, they are loaded
    /// together with the tool they serve and are left out of the request until then, unlike any other tool which offers
    /// itself from the context of a chat.
    /// </remarks>
    private static readonly FrozenDictionary<string, IReadOnlyList<string>> TOOLS_SERVING_ANOTHER_ONE = TOOLS_STORING_RESULTS
        .ToDictionary(toolId => toolId, _ => TOOLS_USING_STORED_RESULTS, StringComparer.Ordinal)
        .Append(new(CREATE_DOCUMENT_TOOL_ID, [DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID]))
        .ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The tools which a model soon needs together with another one, by the ID of that other tool.
    /// </summary>
    /// <remarks>
    /// Whoever finds a paper goes on to read it, and a paper names others to look for. Whoever checks a mail has to find it
    /// first. Whoever moves mails needs the full path of a folder, while the user named only its last part. Whoever looks up a formula mostly puts numbers into it,
    /// while a calculation needs no formula from the book. Whoever judges a loan or an investment needs its formulas, too,
    /// such as the one for the payment of the loan. Wherever the one tool is selected, the other one is as
    /// well, as part of the same collection or of the one which comes along. So this only saves the model a second search
    /// for tools, and changes no selection as COMPANION_TOOL_IDS does.
    /// </remarks>
    private static readonly FrozenDictionary<string, string> TOOLS_LOADED_TOGETHER = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [SEARCH_LITERATURE_TOOL_ID] = READ_PAPER_TOOL_ID,
        [READ_PAPER_TOOL_ID] = SEARCH_LITERATURE_TOOL_ID,
        [CHECK_MAIL_TRUST_TOOL_ID] = SEARCH_MAILS_TOOL_ID,
        [MOVE_MAILS_TOOL_ID] = LIST_MAIL_FOLDERS_TOOL_ID,
        [LOOK_UP_FORMULA_TOOL_ID] = CALCULATE_TOOL_ID,
        [FINANCIAL_MATHEMATICS_TOOL_ID] = LOOK_UP_FORMULA_TOOL_ID,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The tools which a tool brings along when the model loads it, see ToolLoad.
    /// </summary>
    /// <param name="toolId">The tool the model loads.</param>
    /// <returns>The IDs of the other tools, whether the request offers them or not.</returns>
    public static IEnumerable<string> GetToolsLoadedAlong(string toolId)
    {
        if (COMPANION_TOOL_IDS.TryGetValue(toolId, out var companionToolId))
            yield return companionToolId;

        if (TOOLS_LOADED_TOGETHER.TryGetValue(toolId, out var otherToolId))
            yield return otherToolId;

        if (!TOOLS_SERVING_ANOTHER_ONE.TryGetValue(toolId, out var servingToolIds))
            yield break;

        foreach (var servingToolId in servingToolIds)
            yield return servingToolId;
    }

    /// <summary>
    /// Whether a tool which offers itself is of no use before the model loaded another one, see TOOLS_SERVING_ANOTHER_ONE.
    /// </summary>
    /// <remarks>
    /// The tools for stored results also work alone once the chat holds one: the earlier answers name its ID, but the search
    /// reaches no tool which offers itself, so the model could not find them.
    /// </remarks>
    /// <param name="toolId">The tool which offers itself.</param>
    /// <param name="chatThread">The chat of the request.</param>
    /// <returns>True when the tool has to wait until the model loads the one it serves.</returns>
    public static bool WaitsForAnotherTool(string toolId, ChatThread chatThread) =>
        TOOLS_SERVING_ANOTHER_ONE.Values.Any(servingToolIds => servingToolIds.Contains(toolId, StringComparer.Ordinal))
        && (!TOOLS_USING_STORED_RESULTS.Contains(toolId, StringComparer.Ordinal) || chatThread.FindCalculationResults().Count == 0);

    /// <summary>
    /// Whether the chat of a request holds stored results, or may get some from the tools of the request.
    /// </summary>
    /// <remarks>
    /// Without either, the tools which work with such results stay out of the request.
    /// </remarks>
    /// <param name="context">The request being prepared.</param>
    public static bool MayHaveStoredResults(ToolResolutionContext context) => TOOLS_STORING_RESULTS.Any(context.MayOffer) || context.ChatThread.FindCalculationResults().Count > 0;

    /// <summary>
    /// The entries of the tool selection which work with the folders the user chose for a chat, in the order in which
    /// the first selected one shows the list of these folders.
    /// </summary>
    public static readonly IReadOnlyList<string> COLLECTIONS_USING_FOLDERS = [FILES_COLLECTION_ID, CREATE_FILES_COLLECTION_ID, CREATE_TABLE_TOOL_ID];

    /// <summary>
    /// The entries of the tool selection whose tools write files.
    /// </summary>
    public static readonly IReadOnlyList<string> COLLECTIONS_WRITING_FILES = [CREATE_FILES_COLLECTION_ID, CREATE_TABLE_TOOL_ID];

    /// <summary>
    /// The tools which write files, as the model knows them.
    /// </summary>
    /// <remarks>
    /// While a request offers one of them, the Files tools read where it writes, see FilesRoots.
    /// </remarks>
    public static readonly IReadOnlyList<string> TOOLS_WRITING_FILES = [WRITE_FILE_TOOL_ID, CREATE_DOCUMENT_TOOL_ID, CREATE_TABLE_TOOL_ID];

    public static string GetMaxToolCallsFinalResponseInstruction(int maxToolCalls = MAX_TOOL_CALLS) => $"The maximum of {maxToolCalls} tool calls has been reached. No more tools are available. Provide the best possible final answer to the user based on the tool results already available.";

    public static string GetMaxToolResultCharactersFinalResponseInstruction(long maxToolResultCharacters = MAX_TOOL_RESULT_CHARACTERS) => $"The maximum total of {maxToolResultCharacters} characters across tool call results has been exceeded. Do not make any more tool calls. Provide the best possible final answer to the user based on the tool results already available.";

    /// <summary>
    /// What the model is told for its last round, once the run reached a limit.
    /// </summary>
    /// <param name="policy">The rules of the run.</param>
    /// <param name="toolCallCount">How many tools the run called so far.</param>
    /// <param name="toolResultCharacterCount">How many characters their results have together.</param>
    /// <returns>The instruction, or null while the model may call tools.</returns>
    public static string? GetToolCallsUnavailableInstruction(ToolCallingPolicy policy, int toolCallCount, long toolResultCharacterCount)
    {
        if (toolResultCharacterCount > policy.MaxToolResultCharacters)
            return policy.LimitInstruction ?? GetMaxToolResultCharactersFinalResponseInstruction(policy.MaxToolResultCharacters);

        return toolCallCount >= policy.MaxToolCalls
            ? policy.LimitInstruction ?? GetMaxToolCallsFinalResponseInstruction(policy.MaxToolCalls)
            : null;
    }

    /// <summary>
    /// What the model reads as the result of a call which comes after the run reached a limit within the same round.
    /// </summary>
    /// <remarks>
    /// The same text as for the last round, which follows, unless the caller brings an instruction of its own: that one would
    /// not say what became of the call.
    /// </remarks>
    /// <param name="policy">The rules of the run.</param>
    /// <param name="toolCallCount">How many tools the run called so far.</param>
    /// <param name="toolResultCharacterCount">How many characters their results have together.</param>
    /// <returns>The result, or null while the model may call tools.</returns>
    public static string? GetResultBeyondLimit(ToolCallingPolicy policy, int toolCallCount, long toolResultCharacterCount)
    {
        if (policy.LimitInstruction is null)
            return GetToolCallsUnavailableInstruction(policy, toolCallCount, toolResultCharacterCount);

        if (toolResultCharacterCount > policy.MaxToolResultCharacters)
            return $"The tool was not run, because the maximum total of {policy.MaxToolResultCharacters} characters across tool call results has been exceeded.";

        return toolCallCount >= policy.MaxToolCalls
            ? $"The tool was not run, because the maximum of {policy.MaxToolCalls} tool calls has been reached."
            : null;
    }

    /// <summary>
    /// The tools whose usage policy goes into the system prompt.
    /// </summary>
    /// <remarks>
    /// A tool without instructions is offered all the same, but adds nothing to the system prompt,
    /// unless its collection has instructions, see ToolCollectionPrompt. BuildToolPolicyPrompt writes
    /// the policy of exactly these tools, and the system prompt names them as the source of that
    /// part, so the two cannot disagree about which tools take part.<br/><br/>
    /// The tool search brings along the tools the model did not load yet, but whose rule it has to
    /// know, see ToolDefinition.RuleBeforeLoading.
    /// </remarks>
    /// <param name="definitions">The tools a request offers.</param>
    /// <returns>The tools with instructions of their own or of their collection, in the order given.</returns>
    public static IReadOnlyList<ToolDefinition> GetInstructedTools(IEnumerable<ToolDefinition> definitions) => definitions
        .SelectMany(x => x.AnnouncedTools.Prepend(x))
        .Where(x => !string.IsNullOrWhiteSpace(x.SystemPromptInstructions) || GetCollectionPrompt(x) is not null)
        .ToList();

    /// <summary>
    /// Writes the usage policy of the tools a request offers, for the system prompt.
    /// </summary>
    /// <remarks>
    /// The text depends on nothing but the definitions and their order, so the same tools write the
    /// same text, and the prompt cache of a provider keeps working.
    /// </remarks>
    /// <param name="definitions">The tools a request offers.</param>
    /// <returns>The policy, or an empty string when no tool has instructions.</returns>
    public static string BuildToolPolicyPrompt(IEnumerable<ToolDefinition> definitions)
    {
        var policySections = BuildPolicySections(definitions, FrozenSet<string>.Empty);
        if (policySections.Count == 0)
            return string.Empty;

        var toolPolicyPrompt = $"""
                            # Tool usage instructions:
                            You have multiple tools available. Each tool has a different purpose and usage policy. Choose wisely and if you are not sure, always ask the user for clarification. You must follow the usage policy of each tool to ensure accurate and reliable results. Here are the usage policies for each tool:

                            {string.Join("\n\n", policySections)}
                            """;

        return toolPolicyPrompt;
    }

    /// <summary>
    /// Writes the usage policy of each tool which has instructions.
    /// </summary>
    /// <remarks>
    /// Each tool gets a section of its own. A collection with instructions gets one more, once, where
    /// its first tool would stand, and the sections of its tools follow it in the order of the
    /// collection.
    /// </remarks>
    /// <param name="definitions">The tools.</param>
    /// <param name="knownCollectionIds">The collections whose instructions the model has already. Their tools still get their own sections.</param>
    /// <returns>The sections, each with its heading.</returns>
    internal static IReadOnlyList<string> BuildPolicySections(IEnumerable<ToolDefinition> definitions, IReadOnlySet<string> knownCollectionIds)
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

            if (!knownCollectionIds.Contains(collectionPrompt.CollectionId))
                allSections.Add($"## Tool collection `{collectionPrompt.CollectionId}`\n{collectionPrompt.Instructions.Trim()}");

            allSections.AddRange(instructedTools
                .Where(member => GetCollectionPrompt(member)?.CollectionId == collectionPrompt.CollectionId && !string.IsNullOrWhiteSpace(member.SystemPromptInstructions))
                .OrderBy(member => GetPositionInCollection(collectionPrompt, member))
                .Select(GetPolicySection));
        }

        return allSections.Distinct(StringComparer.Ordinal).ToList();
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
    /// switched off, its settings must be complete, the provider must have the confidence it needs,
    /// and the outbound data restriction of the chat must leave one of its tools. What applies to all
    /// entries alike, such as a running response or a model without tools, stays with the caller.
    /// </remarks>
    /// <param name="item">The entry of the catalog.</param>
    /// <param name="providerConfidence">The confidence of the selected provider.</param>
    /// <param name="restriction">Where the chat may still send data.</param>
    /// <returns>True when the entry can be selected.</returns>
    public static bool IsSelectable(ToolCatalogItem item, ConfidenceLevel providerConfidence, OutboundDataRestriction restriction) =>
        item.IsActive &&
        item.ConfigurationState.IsConfigured &&
        IsProviderConfidenceAllowed(providerConfidence, item.MinimumProviderConfidence) &&
        IsOutboundDataAllowed(restriction, item);
}
