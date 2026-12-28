using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Computes with vectors: adds and scales them, and finds products, lengths, distances, angles, and projections.
/// </summary>
/// <remarks>
/// Models compute the components in their heads and round on the way. This tool computes them locally and exactly, checks
/// each result, and gives its decimals, see VectorAlgebra.<br/><br/>
/// It refuses vectors which do not fit the operation before anything is computed, since AngouriMath would answer them
/// with the unevaluated operation. Complex entries are taken only where nothing depends on how a dot product treats them,
/// which is defined in two ways.<br/><br/>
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

    private const string OPERATION_ARGUMENT = "operation";
    private const string VECTORS_ARGUMENT = "vectors";
    private const string COEFFICIENTS_ARGUMENT = "coefficients";
    private const string NORM_TYPE_ARGUMENT = "norm_type";

    /// <summary>
    /// How many entries the vectors of a cross product have.
    /// </summary>
    private const int CROSS_PRODUCT_LENGTH = 3;

    /// <summary>
    /// Two vectors: with a single one, a model may take the list of the vectors for the vector itself.
    /// </summary>
    private const string EXAMPLE_VECTORS = """[["1", "-2.5", "1/3"], ["sqrt(2)", "0", "x"]]""";

    private const string VECTOR_EXPECTATION = $"a whole vector, i.e., a list of its entries, such as {EXAMPLE_VECTORS} for two vectors with three entries";

    private static readonly Dictionary<string, LinearAlgebraOperation> OPERATIONS = new(StringComparer.Ordinal)
    {
        ["add_vectors"] = LinearAlgebraOperation.ADD_VECTORS,
        ["subtract_vectors"] = LinearAlgebraOperation.SUBTRACT_VECTORS,
        ["scale_vector"] = LinearAlgebraOperation.SCALE_VECTOR,
        ["linear_combination"] = LinearAlgebraOperation.LINEAR_COMBINATION,
        ["dot"] = LinearAlgebraOperation.DOT,
        ["cross"] = LinearAlgebraOperation.CROSS,
        ["norm"] = LinearAlgebraOperation.NORM,
        ["normalize"] = LinearAlgebraOperation.NORMALIZE,
        ["distance"] = LinearAlgebraOperation.DISTANCE,
        ["angle"] = LinearAlgebraOperation.ANGLE,
        ["project"] = LinearAlgebraOperation.PROJECT,
    };

    private static readonly Dictionary<string, VectorNorm> NORM_TYPES = new(StringComparer.Ordinal)
    {
        ["euclidean"] = VectorNorm.EUCLIDEAN,
        ["manhattan"] = VectorNorm.MANHATTAN,
        ["maximum"] = VectorNorm.MAXIMUM,
    };

    private static readonly string[] OPERATION_NAMES = [..OPERATIONS.Keys];

    private static readonly string[] NORM_TYPE_NAMES = [..NORM_TYPES.Keys];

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
                .RequiredEnum(OPERATION_ARGUMENT, "What to do with the vectors. add_vectors takes two vectors or more, linear_combination one or more, scale_vector, norm, and normalize one, and every other operation two. subtract_vectors takes the second vector from the first one, and project projects the first vector onto the second one. dot, norm, normalize, distance, angle, and project take real entries only.", OPERATION_NAMES)
                .RequiredStringLists(VECTORS_ARGUMENT, $"The vectors in their order. Every vector is a list of its own with one string for each entry, e.g., {EXAMPLE_VECTORS} for two vectors with three entries. All vectors have the same number of entries, at most {MathLimits.MAX_VECTOR_LENGTH}, and exactly {CROSS_PRODUCT_LENGTH} for cross. One call takes at most {MathLimits.MAX_VECTORS} vectors. An entry is a number or a formula. {CalculateTool.NUMBER_SYNTAX}. A list which holds only the ID of a stored vector, such as [\"r1\"], stands for that whole vector.")
                .OptionalStringArray(COEFFICIENTS_ARGUMENT, "Only for scale_vector and linear_combination, and required there: the numbers or formulas to multiply the vectors by, in the order of the vectors, i.e., one for scale_vector and one for each vector for linear_combination.")
                .OptionalEnum(NORM_TYPE_ARGUMENT, "Only for norm and distance: how to measure the length. euclidean is the usual length, manhattan the sum of the absolute values of the entries, and maximum the largest one of them. Leave it out for euclidean.", NORM_TYPE_NAMES)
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
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) => DescribeRequest(await this.ReadRequestAsync(arguments, context.CalculationResults, context.PromptInjectionScope, token));

    /// <summary>
    /// Says what a computation is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The computation, as ReadRequest read it.</param>
    internal static ToolCallDescription DescribeRequest(LinearAlgebraRequest request)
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
        var request = await this.ReadRequestAsync(arguments, context.CalculationResults, context.PromptInjectionScope, token);
        var answer = await computationService.ComputeAsync(computationToken => Compute(request, logger, computationToken), token);
        if (context.CalculationResults is not { } store || !answer.IsWorthStoring)
            return new() { JsonContent = answer.ToJson() };

        if (answer.Verification is SymbolicVerification.FAILED)
            return new() { JsonContent = answer.ToJson(null, "The result was not stored, since it failed its check, so no ID names it.") };

        return await store.StoreAsync(answer.ToNewResult(context.ToolCallId), token) is { } stored
            ? new() { JsonContent = answer.ToJson(stored), StoredResults = [stored] }
            : new() { JsonContent = answer.ToJson(null, "The result could not be stored, so no ID names it.") };
    }

    /// <summary>
    /// Reads the arguments and the stored results they name.
    /// </summary>
    private async Task<LinearAlgebraRequest> ReadRequestAsync(JsonElement arguments, CalculationResultStore? store, PromptInjectionReportingScope? reportingScope, CancellationToken token)
    {
        var request = ReadRequest(arguments, store);
        if (store is null || request.Vectors.All(vector => vector.Stored is null))
            return request;

        var vectors = new List<VectorArgument>(request.Vectors.Count);
        foreach (var vector in request.Vectors)
        {
            if (vector.Stored is not { } stored)
            {
                vectors.Add(vector);
                continue;
            }

            // The same result may stand for several vectors, but its file is read once:
            if (vectors.FirstOrDefault(other => other.Stored == stored) is { } known)
            {
                vectors.Add(known);
                continue;
            }

            var read = await StoredResultArguments.ReadVectorAsync(stored, store, guardService, reportingScope, token);
            vectors.Add(vector with { Entries = read.Entries, Origin = read.Origin });
        }

        CheckInputLength(vectors, request.Coefficients);
        return request with { Vectors = vectors };
    }

    /// <summary>
    /// Reads the arguments, and refuses each one which the operation does not use, and vectors which do not fit it.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>The computation, without the entries of the stored results it names.</returns>
    internal static LinearAlgebraRequest ReadRequest(JsonElement arguments, CalculationResultStore? store = null)
    {
        var operationName = ToolArgumentReader.ReadRequiredChoice(arguments, OPERATION_ARGUMENT, OPERATION_NAMES);
        var operation = OPERATIONS[operationName];
        var lists = ExpressionLists.ReadRequiredLists(arguments, VECTORS_ARGUMENT, "vector", VECTOR_EXPECTATION);
        var coefficients = ExpressionLists.ReadOptionalList(arguments, COEFFICIENTS_ARGUMENT, "for any operation but scale_vector and linear_combination");
        var normType = ToolArgumentReader.ReadOptionalChoice(arguments, NORM_TYPE_ARGUMENT, NORM_TYPE_NAMES, "for the usual length, and for any operation but norm and distance");

        var given = new OperationArguments(operationName);
        var takesCoefficients = operation is LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.LINEAR_COMBINATION;
        given.RefuseUnused(COEFFICIENTS_ARGUMENT, coefficients, takesCoefficients);
        given.Require(COEFFICIENTS_ARGUMENT, coefficients, takesCoefficients, "it names the numbers the vectors are multiplied by");
        given.RefuseUnused(NORM_TYPE_ARGUMENT, normType, operation is LinearAlgebraOperation.NORM or LinearAlgebraOperation.DISTANCE);

        CheckCount(operation, operationName, lists.Count);
        VectorArgument[] vectors = [..lists.Select((entries, index) => StoredResultArguments.FindVector(entries, $"Vector {index + 1}", store) is { } stored ? new VectorArgument([], stored) : new VectorArgument(entries))];
        CheckLengths(operation, vectors);
        if (coefficients is not null && coefficients.Count != vectors.Length)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes one coefficient for each vector, but argument '{COEFFICIENTS_ARGUMENT}' has {coefficients.Count:N0} and argument '{VECTORS_ARGUMENT}' has {vectors.Length:N0}."));

        CheckInputLength(vectors, coefficients ?? []);
        return new(operation, vectors, coefficients ?? [], normType is null ? VectorNorm.EUCLIDEAN : NORM_TYPES[normType]);
    }

    private static void CheckCount(LinearAlgebraOperation operation, string operationName, int count)
    {
        var expectation = operation switch
        {
            LinearAlgebraOperation.ADD_VECTORS => count >= 2 ? null : "at least two vectors",
            LinearAlgebraOperation.LINEAR_COMBINATION => count >= 1 ? null : "at least one vector",
            LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.NORM or LinearAlgebraOperation.NORMALIZE => count == 1 ? null : "exactly one vector",
            _ => count == 2 ? null : "exactly two vectors",
        };

        if (expectation is not null)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes {expectation}, but argument '{VECTORS_ARGUMENT}' has {count:N0}."));

        if (count > MathLimits.MAX_VECTORS)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{VECTORS_ARGUMENT}' has {count:N0} vectors, but one call takes at most {MathLimits.MAX_VECTORS}."));
    }

    private static void CheckInputLength(IReadOnlyList<VectorArgument> vectors, IReadOnlyList<string> coefficients)
    {
        var length = vectors.Sum(vector => vector.Entries.Sum(entry => (long)entry.Length)) + coefficients.Sum(coefficient => (long)coefficient.Length);
        if (length > MathLimits.MAX_VECTOR_INPUT_LENGTH)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"All entries and coefficients together have {length:N0} characters, but at most {MathLimits.MAX_VECTOR_INPUT_LENGTH:N0} are read."));
    }

    private static void CheckLengths(LinearAlgebraOperation operation, IReadOnlyList<VectorArgument> vectors)
    {
        for (var index = 0; index < vectors.Count; index++)
        {
            var length = vectors[index].Length;
            if (length == 0)
                throw new ArgumentException($"Vector {index + 1} has no entries.");

            if (length > MathLimits.MAX_VECTOR_LENGTH)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Vector {index + 1} has {length:N0} entries, but a vector has at most {MathLimits.MAX_VECTOR_LENGTH}."));

            if (length != vectors[0].Length)
                throw new ArgumentException($"All vectors must have the same number of entries, but vector 1 has {vectors[0].Length} and vector {index + 1} has {length}.");

            if (operation is LinearAlgebraOperation.CROSS && length != CROSS_PRODUCT_LENGTH)
                throw new ArgumentException($"A cross product takes vectors with exactly {CROSS_PRODUCT_LENGTH} entries, but vector {index + 1} has {length}.");
        }
    }

    /// <summary>
    /// Carries out the operation.
    /// </summary>
    /// <param name="request">The computation, with the entries of the stored results it names.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>What the model gets to know, before the result is stored.</returns>
    internal static LinearAlgebraAnswer Compute(LinearAlgebraRequest request, ILogger logger, CancellationToken token)
    {
        var operationName = OPERATIONS.First(pair => pair.Value == request.Operation).Key;
        IReadOnlyList<Entity>[] vectors = [..request.Vectors.Select((vector, number) => (IReadOnlyList<Entity>)[..vector.Entries.Select((entry, index) => VectorEntryReader.Read(entry, $"{VECTORS_ARGUMENT}, entry {index + 1} of vector {number + 1}"))])];
        Entity[] coefficients = [..request.Coefficients.Select((coefficient, index) => VectorEntryReader.Read(coefficient, $"{COEFFICIENTS_ARGUMENT}, entry {index + 1}"))];
        var question = new JsonObject
        {
            ["operation"] = operationName,
            ["vectors"] = new JsonArray([..vectors.Select((vector, number) => JsonValue.Create(request.Vectors[number].Stored?.Id ?? MathFormatting.ToText(MathS.Vector([..vector]), $"Vector {number + 1} as read")))]),
        };

        if (coefficients.Length > 0)
            question["coefficients"] = new JsonArray([..coefficients.Select(coefficient => JsonValue.Create(MathFormatting.ToText(coefficient, "A coefficient as read")))]);

        if (request.Operation is LinearAlgebraOperation.NORM or LinearAlgebraOperation.DISTANCE)
            question["norm_type"] = NORM_TYPES.First(pair => pair.Value == request.Norm).Key;

        var issues = new List<string>();
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, logger, token);
        var domain = coefficients.All(realEntryTest.IsReal) && vectors.All(vector => vector.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        if (TakesRealEntriesOnly(request.Operation))
        {
            if (domain is Domain.Complex)
                throw RefuseComplexEntry(operationName, vectors, realEntryTest);

            if (vectors.Any(vector => vector.Any(MathVariables.HasAny)))
                issues.Add("The variables stand for real numbers.");
        }

        return new(operationName, question, Compute(request, new VectorAlgebra(domain, doubtfulValues, issues, logger, token), vectors, coefficients), [..request.Vectors.Select(vector => vector.Origin).OfType<StoredResultOrigin>().Distinct()], issues);
    }

    private static LinearAlgebraResult Compute(LinearAlgebraRequest request, VectorAlgebra algebra, IReadOnlyList<Entity>[] vectors, Entity[] coefficients) => request.Operation switch
    {
        LinearAlgebraOperation.ADD_VECTORS => algebra.Add(vectors),
        LinearAlgebraOperation.SUBTRACT_VECTORS => algebra.Subtract(vectors[0], vectors[1]),
        LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.LINEAR_COMBINATION => algebra.Combine(coefficients, vectors),
        LinearAlgebraOperation.DOT => algebra.Dot(vectors[0], vectors[1]),
        LinearAlgebraOperation.CROSS => algebra.Cross(vectors[0], vectors[1]),
        LinearAlgebraOperation.NORM => algebra.Norm(vectors[0], request.Norm),
        LinearAlgebraOperation.NORMALIZE => algebra.Normalize(vectors[0]),
        LinearAlgebraOperation.DISTANCE => algebra.Distance(vectors[0], vectors[1], request.Norm),
        LinearAlgebraOperation.ANGLE => algebra.Angle(vectors[0], vectors[1]),
        _ => algebra.Project(vectors[0], vectors[1]),
    };

    private static bool TakesRealEntriesOnly(LinearAlgebraOperation operation) => operation is LinearAlgebraOperation.DOT or LinearAlgebraOperation.NORM or LinearAlgebraOperation.NORMALIZE or LinearAlgebraOperation.DISTANCE or LinearAlgebraOperation.ANGLE or LinearAlgebraOperation.PROJECT;

    private static MathComputationException RefuseComplexEntry(string operationName, IReadOnlyList<Entity>[] vectors, RealEntryTest realEntryTest)
    {
        var number = Array.FindIndex(vectors, vector => !vector.All(realEntryTest.IsReal));
        var index = vectors[number].TakeWhile(realEntryTest.IsReal).Count();
        return new($"Entry {index + 1} of vector {number + 1} is '{MathFormatting.ToText(vectors[number][index], "An entry as read")}', which is not real, but the operation '{operationName}' takes real numbers only. For complex ones, a dot product is defined in two ways, with and without conjugation, and lengths, distances, angles, and projections depend on it.");
    }
}