using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Provider;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// Lets the model show the user stored calculation results again, below the answer it is writing.
/// </summary>
/// <remarks>
/// A result stands below the answer which computed it. Many messages later, nobody wants to look for that answer, so the
/// user asks the AI for the result instead. The new answer then keeps the same reference as the earlier one, and the
/// result lives until neither of them is there anymore, see ChatCalculationResults.<br/><br/>
///
/// Nobody selects the tool. It offers itself together with Read Result, see ToolSelectionRules.TOOLS_USING_STORED_RESULTS.
/// </remarks>
public sealed class ShowResultTool : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ShowResultTool).Namespace, nameof(ShowResultTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ShowResultTool).Namespace, nameof(ShowResultTool));

    private const string IDS_ARGUMENT = "ids";

    /// <summary>
    /// How many results one call shows. More of them would bury the answer.
    /// </summary>
    private const int MAX_IDS = 20;

    /// <summary>
    /// How long an ID may be. The longest one an answer can hold is much shorter.
    /// </summary>
    private const int MAX_ID_LENGTH = 40;

    private const string SYSTEM_PROMPT_INSTRUCTIONS =
        """
        Use `show_result` when the user wants to see, open, save, or export a stored result, i.e., one which has an ID such as `r1`, or asks where it is. The result then appears together with your answer, where the user can open it with all of its values and export it as an Excel or CSV file.
        - A result which a tool stored for the answer you are writing appears with it anyway. Do not call `show_result` for it.
        - Never write out the values of a stored result instead. Tell the user in one sentence that the result comes with your answer, and do not describe where in the window it appears.
        """;

    /// <summary>
    /// What the instructions add once the model can write such a result into a file itself.
    /// </summary>
    private const string CREATE_TABLE_INSTRUCTIONS =
        """
        - When the user wants a file, e.g., to export `r1` to Excel, write it with `create_table` and its argument `stored_result` instead.
        """;

    public string ImplementationKey => ToolSelectionRules.SHOW_RESULT_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.SHOW_RESULT_TOOL_ID,
        ImplementationKey = ToolSelectionRules.SHOW_RESULT_TOOL_ID,

        // Only a chat stores results, see ChatCalculationResults:
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT],
        },

        Activation = ToolActivation.CONTEXT,

        // The model learns nothing but the IDs and the sizes, which it was told when the results were computed:
        MinimumProviderConfidence = ConfidenceLevel.NONE,

        SystemPromptInstructions = SYSTEM_PROMPT_INSTRUCTIONS,
        Function = new()
        {
            Name = ToolSelectionRules.SHOW_RESULT_TOOL_ID,
            DescriptionForLLM = "Show the user stored calculation results of this chat, which have IDs such as r1, together with your answer. There, the user can open them with all of their values and export them as Excel or CSV files.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredStringArray(IDS_ARGUMENT, $"The IDs of the stored results to show, e.g., [\"r1\"], at most {MAX_IDS}.")
                .Build(),
        },
    };

    /// <inheritdoc />
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(ToolSelectionRules.MayHaveStoredResults(context) ? definition.Function : null);

    /// <inheritdoc />
    /// <remarks>
    /// Without Create Table, which the user may not have selected, the export of the shown result is the way to a file.
    /// </remarks>
    public ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(context.MayOffer(ToolSelectionRules.CREATE_TABLE_TOOL_ID) ? $"{definition.SystemPromptInstructions}\n{CREATE_TABLE_INSTRUCTIONS}" : definition.SystemPromptInstructions);

    public string Icon => AppIcons.TOOL_SHOW_RESULT;

    // The model gets IDs, kinds, and sizes only, and none of the texts in the files:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    // The results lie in the folder of the chat:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Show Stored Result");

    public string GetDescription() => TA("Lets the AI show you long results of calculations, which AI Studio stores with your chat, once more. They then appear below the new answer, where you can open and export them.");

    /// <inheritdoc />
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var results = await FindResultsAsync(arguments, context.CalculationResults, token);
        return new([
            results.Count is 1
                ? new(TB("The AI wants to show the stored result '{0}' below its answer."), [ToolCallValue.Of(results[0].Id)])
                : new(TB("The AI wants to show these stored results below its answer: {0}."), [ToolCallValue.List([..results.Select(result => result.Id)])]),
        ]);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var results = await FindResultsAsync(arguments, context.CalculationResults, token);
        return new()
        {
            JsonContent = new JsonObject
            {
                ["shown_with_your_answer"] = new JsonArray([..results.Select(result => JsonValue.Create(result.DescriptionForModel))]),
            },
            StoredResults = [..results.Select(result => result with { ToolCallId = context.ToolCallId })],
        };
    }

    /// <summary>
    /// Finds the results a call names.
    /// </summary>
    /// <remarks>
    /// Opens their files as well: showing a result which nobody can open would be of no use to the user.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The references in the order the model named them, each of them once.</returns>
    /// <exception cref="ArgumentException">An ID is none, names no result, or one whose file cannot be used.</exception>
    private static async Task<IReadOnlyList<StoredCalculationResult>> FindResultsAsync(JsonElement arguments, CalculationResultStore? store, CancellationToken token)
    {
        var results = new List<StoredCalculationResult>();
        foreach (var id in ToolArgumentReader.ReadRequiredLines(arguments, IDS_ARGUMENT, MAX_IDS, MAX_ID_LENGTH))
        {
            if (!CalculationResultId.TryGetNumber(id, out _))
                throw new ArgumentException($"Every value of argument '{IDS_ARGUMENT}' must be the ID of a stored result, such as r1, but one was '{id}'. {StoredResultArguments.DescribeResults(store)}");

            var result = StoredResultArguments.Find(id, $"A value of argument '{IDS_ARGUMENT}'", store);
            await using var reader = await StoredResultArguments.OpenAsync(result, store!, token);
            results.Add(result);
        }

        return results;
    }
}