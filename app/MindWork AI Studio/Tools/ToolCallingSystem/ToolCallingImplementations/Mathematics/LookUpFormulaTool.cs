using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Looks up formulas in the formula book, with the meaning of their variables, their conditions, and their sources.
/// </summary>
/// <remarks>
/// Models state formulas from memory and mix up their variants, such as payments at the beginning or at the end of a
/// period. This tool hands them the entry of the book instead, whether they explain a formula or compute with it.
/// The tools which compute with formulas take them from the same book, see FormulaExpression, so what an answer
/// shows and what was computed cannot drift apart.<br/><br/>
/// Its result holds nothing but texts which come with AI Studio, so it opens no way for content from outside and needs
/// no prompt injection filter. The sources of a formula do not appear as sources of the answer: the tool never read
/// them, so the model names them in its answer. See "Formula Book" in documentation/Tools.md.
/// </remarks>
public sealed class LookUpFormulaTool(MathComputationService computationService) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(LookUpFormulaTool).Namespace, nameof(LookUpFormulaTool));

    private const string QUERY_ARGUMENT = "query";

    /// <summary>
    /// How long a query may be. Enough for the IDs of dozens of formulas.
    /// </summary>
    private const int MAX_QUERY_CHARACTERS = 1_000;

    /// <summary>
    /// How many formulas a result holds in full. It names the others only, and the model looks up the one it needs by its ID.
    /// </summary>
    internal const int MAX_FULL_ENTRIES = 3;

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Look up a formula with `look_up_formula` before you state it or compute with it, even when you know it by heart.";

    /// <summary>
    /// The areas of the book, for the model.
    /// </summary>
    private static readonly string AREAS = string.Join("; ", Enum.GetValues<FormulaArea>().Select(area => area.Topics));

    public string ImplementationKey => ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID,
        ImplementationKey = ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Mathematics collection states it, see MathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}} This holds for the areas which the description of the tool names.
                                   - Compare the description, the `variables`, and the `conditions` with the task before you use a formula, e.g., whether payments are due at the beginning or at the end of a period, and whether a rate is one per year or per month.
                                   - To compute, put the numbers into `expression` and pass it to the tool which `compute_with` names. Write a sum over a list of values out term by term first, as `written_out_example` shows for three values.
                                   - When you show a formula, take it from `latex`, explain its variables, and name its `sources` as links in your answer. Never add a source of your own.
                                   - When the book does not hold a formula, say that it comes from your own knowledge.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID,
            DescriptionForLLM = $"Look up formulas in a formula book, e.g., for the net present value or the payment of a loan: the LaTeX, what each variable stands for and in which unit, when the formula holds, how to compute with it, and its sources. The book covers {AREAS}.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredString(QUERY_ARGUMENT, "A few words in English or German on what the formula is for, e.g., 'monthly payment of a loan', or the IDs of formulas from an earlier result, separated by commas.")
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_FORMULA_BOOK;

    // The formula book comes with AI Studio:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Formula Book");

    public string GetDescription() => TB("Lets the AI look up formulas instead of stating them from memory, e.g., for the net present value or the payment of a loan. Each formula comes with the meaning of its variables, the conditions under which it holds, and its sources. The formula book is part of AI Studio, so nothing is searched on the web.");

    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolCallDescription?>(new([new ToolCallSentence(TB("The AI wants to look up '{0}' in the formula book."), [ToolCallValue.Of(ReadQuery(arguments))])]));

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var query = ReadQuery(arguments);
        var offeredToolIds = context.OfferedToolDefinitions.Select(definition => definition.Id).ToHashSet(StringComparer.Ordinal);
        return new ToolExecutionResult { JsonContent = await computationService.ComputeAsync(_ => LookUp(query, offeredToolIds), token) };
    }

    private static string ReadQuery(JsonElement arguments)
    {
        var query = ToolArgumentReader.ReadRequiredString(arguments, QUERY_ARGUMENT);
        if (query.Length > MAX_QUERY_CHARACTERS)
            throw new ArgumentException($"Argument '{QUERY_ARGUMENT}' must be at most {MAX_QUERY_CHARACTERS} characters long, but had {query.Length}.");

        return query;
    }

    /// <summary>
    /// Finds the formulas which fit a query and writes them for the model.
    /// </summary>
    /// <param name="query">What the model asks for.</param>
    /// <param name="offeredToolIds">The IDs of the tools which the model may call, of which an entry names one.</param>
    internal static JsonObject LookUp(string query, IReadOnlySet<string> offeredToolIds)
    {
        var formulas = FormulaSearch.Search(query);
        if (formulas.Count is 0)
            return new JsonObject
            {
                ["formulas"] = new JsonArray(),
                ["message"] = $"The formula book holds no formula which fits these words. It covers {AREAS}.",
            };

        var result = new JsonObject { ["formulas"] = new JsonArray([..formulas.Take(MAX_FULL_ENTRIES).Select(formula => FormulaWriter.WriteEntry(formula, offeredToolIds))]) };
        if (formulas.Count > MAX_FULL_ENTRIES)
            result["further_formulas"] = new JsonObject(formulas.Skip(MAX_FULL_ENTRIES).Select(formula => KeyValuePair.Create<string, JsonNode?>(formula.Id, formula.Name)));

        return result;
    }
}