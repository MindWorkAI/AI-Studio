using System.Text.Json;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Computes with vectors: adds and scales them, and finds products, lengths, distances, angles, and projections.
/// </summary>
/// <remarks>
/// Models compute the components in their heads and round on the way. This tool computes them locally and exactly, checks
/// each result, and gives its decimals, see VectorAlgebra.<br/><br/>
/// It refuses vectors which do not fit the operation before anything is computed, since AngouriMath would answer them
/// with the unevaluated operation, see LinearAlgebraArguments. Complex entries are taken only where nothing depends on how
/// a dot product treats them, which is defined in two ways, see LinearAlgebraComputation.<br/><br/>
/// A long result is stored with the chat, and the model gets its ID and rounded decimals, see CalculationResultStore. In
/// a later call, the ID stands for the exact entries.<br/><br/>
/// Like Calculate, its result holds nothing but the entries of the model and what was computed from them, so it needs no
/// prompt injection filter, and nothing leaves AI Studio. Only the entries of a stored result pass the filter, since they
/// may come from a chat which somebody imported, see StoredResultTexts. The tool belongs to the Mathematics collection,
/// see MathematicsToolCollection.
/// </remarks>
public sealed class LinearAlgebraTool(MathComputationService computationService, PromptInjectionGuardService guardService, ILogger<LinearAlgebraTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(LinearAlgebraTool).Namespace, nameof(LinearAlgebraTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(LinearAlgebraTool).Namespace, nameof(LinearAlgebraTool));

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `linear_algebra` for every computation with vectors, such as a dot or cross product, a length, an angle, or a projection. Never compute the components yourself.";

    public string ImplementationKey => ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
        ImplementationKey = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Mathematics collection states it, see MathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}}
                                   - It takes vectors only, no matrices.
                                   - Pass exact entries, such as `1/3` or `sqrt(2)`, never rounded ones, such as `0.333`. `vectors` in the result shows how they were read.
                                   - `result` is the exact answer in plain syntax, and `result_latex` the same for your reply, where a vector stands as a column. A `condition` says where the result holds, e.g., `not (a = 0 and b = 0)`; mention it.
                                   - `decimal`, or `decimals` with one for each entry of a vector, comes with a result without variables. Give it with the `digits` returned, never more.
                                   - A result with more than {{MathLimits.MAX_ENTRIES_SHOWN_IN_FULL}} entries is stored with the chat, and `stored_result` names it by an ID, such as `r1`. The stored result keeps all exact entries and digits. Unless they are whole numbers or have variables, you get no `result`, only `decimals` rounded to {{MathLimits.ROUNDED_DIGITS}} digits.
                                   - To compute with a stored vector, pass its ID as the only entry of a vector, e.g., `[["r1"]]`. The tool then takes the exact entries, so never copy the rounded ones. `vectors` in the result shows the ID.
                                   - `angle` gives the angle in radians, with `degrees` for its decimal in degrees and `degrees_exact` when that is a rational number.
                                   - `verification` says how the result was checked: `proved` for all numbers for which it has a value, `passed`, when it was only checked numerically, `failed`, or `not_possible`. Never present a result with `failed` as correct, and say when the check was `not_possible`.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
            DescriptionForLLM = "Compute with vectors locally: add, subtract, and scale them, take a dot product or cross product, and find a length, a distance, the angle between two vectors, or a projection. Fractions, roots, and variables stay exact, and each result is checked where possible.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredEnum(LinearAlgebraArguments.OPERATION, "What to do with the vectors. add_vectors takes two vectors or more, linear_combination one or more, scale_vector, norm, and normalize one, and every other operation two. subtract_vectors takes the second vector from the first one, and project projects the first vector onto the second one. dot, norm, normalize, distance, angle, and project take real entries only.", LinearAlgebraArguments.OPERATION_NAMES)
                .RequiredStringLists(LinearAlgebraArguments.VECTORS, $"The vectors in their order. Every vector is a list of its own with one string for each entry, e.g., {LinearAlgebraArguments.EXAMPLE_VECTORS} for two vectors with three entries. All vectors have the same number of entries, at most {MathLimits.MAX_VECTOR_LENGTH}, and exactly {LinearAlgebraArguments.CROSS_PRODUCT_LENGTH} for cross. One call takes at most {MathLimits.MAX_VECTORS} vectors. An entry is a number or a formula. {CalculateTool.NUMBER_SYNTAX}. A list which holds only the ID of a stored vector, such as [\"r1\"], stands for that whole vector.")
                .OptionalStringArray(LinearAlgebraArguments.COEFFICIENTS, "Only for scale_vector and linear_combination, and required there: the numbers or formulas to multiply the vectors by, in the order of the vectors, i.e., one for scale_vector and one for each vector for linear_combination.")
                .OptionalEnum(LinearAlgebraArguments.NORM_TYPE, "Only for norm and distance: how to measure the length. euclidean is the usual length, manhattan the sum of the absolute values of the entries, and maximum the largest one of them. Leave it out for euclidean.", LinearAlgebraArguments.NORM_TYPE_NAMES)
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_LINEAR_ALGEBRA;

    // Everything is computed locally:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Linear Algebra");

    public string GetDescription() => TA("Lets the AI compute with vectors: add and scale them, take their dot product or cross product, and find lengths, distances, angles, and projections. Results stay exact and are checked where possible, right on your computer.");

    /// <inheritdoc />
    /// <remarks>
    /// Shows the entries as the model wrote them: reading them as mathematics takes the computation service, which no
    /// confirmation should wait for. The entries of a stored result are read all the same, since a file which cannot be
    /// used is a reason to refuse the call.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) => DescribeRequest(await LinearAlgebraArguments.ReadAsync(arguments, context.CalculationResults, guardService, context.PromptInjectionScope, token));

    /// <summary>
    /// Says what a computation is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The computation, as LinearAlgebraArguments read it.</param>
    private static ToolCallDescription DescribeRequest(LinearAlgebraRequest request)
    {
        string[] shown = [..request.Vectors.Select(vector => vector.Description)];
        var first = ToolCallValue.Of(shown[0]);
        var second = ToolCallValue.Of(shown[^1]);
        var all = ToolCallValue.List(shown);
        List<ToolCallSentence> sentences =
        [
            request.Operation switch
            {
                LinearAlgebraOperation.ADD_VECTORS => new(TB("The AI wants to add the vectors {0}."), [all]),
                LinearAlgebraOperation.SUBTRACT_VECTORS => new(TB("The AI wants to subtract the vector '{0}' from the vector '{1}'."), [second, first]),
                LinearAlgebraOperation.SCALE_VECTOR => new(TB("The AI wants to multiply the vector '{0}' by '{1}'."), [first, ToolCallValue.Of(request.Coefficients[0])]),
                LinearAlgebraOperation.LINEAR_COMBINATION => new(TB("The AI wants to multiply the vectors {0} by the numbers {1}, in this order, and to add up the results."), [all, ToolCallValue.List(request.Coefficients)]),
                LinearAlgebraOperation.DOT => new(TB("The AI wants to calculate the dot product of the vectors '{0}' and '{1}'."), [first, second]),
                LinearAlgebraOperation.CROSS => new(TB("The AI wants to calculate the cross product of the vectors '{0}' and '{1}'."), [first, second]),
                LinearAlgebraOperation.NORM => new(TB("The AI wants to calculate the length of the vector '{0}'."), [first]),
                LinearAlgebraOperation.NORMALIZE => new(TB("The AI wants to scale the vector '{0}' to a length of 1."), [first]),
                LinearAlgebraOperation.DISTANCE => new(TB("The AI wants to calculate the distance between the vectors '{0}' and '{1}'."), [first, second]),
                LinearAlgebraOperation.ANGLE => new(TB("The AI wants to calculate the angle between the vectors '{0}' and '{1}'."), [first, second]),
                _ => new ToolCallSentence(TB("The AI wants to project the vector '{0}' onto the vector '{1}'."), [first, second]),
            }
        ];

        if (request.Norm is VectorNorm.MANHATTAN)
            sentences.Add(new(TB("The AI wants to use the Manhattan norm, i.e., the sum of the absolute values of all entries.")));

        if (request.Norm is VectorNorm.MAXIMUM)
            sentences.Add(new(TB("The AI wants to use the maximum norm, i.e., the largest absolute value of all entries.")));

        return new(sentences);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = await LinearAlgebraArguments.ReadAsync(arguments, context.CalculationResults, guardService, context.PromptInjectionScope, token);
        var answer = await computationService.ComputeAsync(computationToken => LinearAlgebraComputation.Compute(request, logger, computationToken), token);
        if (context.CalculationResults is not { } store || !answer.IsWorthStoring)
            return new() { JsonContent = answer.ToJson() };

        if (answer.Verification is SymbolicVerification.FAILED)
            return new() { JsonContent = answer.ToJson(null, "The result was not stored, since it failed its check, so no ID names it.") };

        return await store.StoreAsync(answer.ToNewResult(context.ToolCallId), token) is { } stored
            ? new() { JsonContent = answer.ToJson(stored), StoredResults = [stored] }
            : new() { JsonContent = answer.ToJson(null, "The result could not be stored, so no ID names it.") };
    }
}