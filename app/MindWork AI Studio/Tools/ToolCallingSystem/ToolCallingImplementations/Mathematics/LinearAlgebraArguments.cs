using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Reads the arguments of a call of linear_algebra, and refuses whatever does not fit its operation.
/// </summary>
/// <remarks>
/// The schema can only say which arguments are optional, and some providers do not hold a model to it. So this class checks
/// everything about the arguments which needs no mathematics, before anybody confirms the call and before anything is
/// computed.
/// </remarks>
internal static class LinearAlgebraArguments
{
    public const string OPERATION = "operation";
    public const string VECTORS = "vectors";
    public const string COEFFICIENTS = "coefficients";
    public const string NORM_TYPE = "norm_type";

    /// <summary>
    /// How many entries the vectors of a cross product have.
    /// </summary>
    public const int CROSS_PRODUCT_LENGTH = 3;

    /// <summary>
    /// Two vectors: with a single one, a model may take the list of the vectors for the vector itself.
    /// </summary>
    public const string EXAMPLE_VECTORS = """[["1", "-2.5", "1/3"], ["sqrt(2)", "0", "x"]]""";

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

    /// <summary>
    /// The operations, as the model names them.
    /// </summary>
    public static readonly string[] OPERATION_NAMES = [..OPERATIONS.Keys];

    /// <summary>
    /// The ways to measure a length, as the model names them.
    /// </summary>
    public static readonly string[] NORM_TYPE_NAMES = [..NORM_TYPES.Keys];

    /// <summary>
    /// The name of an operation, as the model uses it.
    /// </summary>
    /// <param name="operation">The operation.</param>
    public static string NameOf(LinearAlgebraOperation operation) => OPERATIONS.First(pair => pair.Value == operation).Key;

    /// <summary>
    /// The name of a way to measure a length, as the model uses it.
    /// </summary>
    /// <param name="norm">The way to measure a length.</param>
    public static string NameOf(VectorNorm norm) => NORM_TYPES.First(pair => pair.Value == norm).Key;

    /// <summary>
    /// Reads the arguments and the stored results they name.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <param name="guardService">Filters what the file of a stored result says besides numbers.</param>
    /// <param name="reportingScope">The action the call belongs to.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The computation with all of its entries.</returns>
    /// <exception cref="ArgumentException">The arguments do not fit the operation, or a stored result cannot be used.</exception>
    public static async Task<LinearAlgebraRequest> ReadAsync(JsonElement arguments, CalculationResultStore? store, PromptInjectionGuardService guardService, PromptInjectionReportingScope? reportingScope, CancellationToken token)
    {
        var request = Read(arguments, store);
        if (store is null || request.Vectors.All(vector => vector.Stored is null))
            return request;

        // The same result may stand for several vectors, but its file is read once:
        var results = new Dictionary<string, StoredResultEntries>(StringComparer.Ordinal);
        foreach (var stored in request.Vectors.Select(vector => vector.Stored).OfType<StoredCalculationResult>().DistinctBy(stored => stored.Id))
            results.Add(stored.Id, await StoredResultArguments.ReadEntriesAsync(stored, store, guardService, reportingScope, token));

        VectorArgument[] vectors = [..request.Vectors.Select(vector => vector.Stored is { } stored ? vector with { Entries = results[stored.Id].VectorEntries, Origin = results[stored.Id].Origin } : vector)];
        CheckInputLength(vectors, request.Coefficients);
        return request with { Vectors = vectors };
    }

    /// <summary>
    /// Reads the arguments, and refuses each one which the operation does not use, and vectors which do not fit it.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>The computation, without the entries of the stored results it names.</returns>
    /// <exception cref="ArgumentException">The arguments do not fit the operation, or name a stored result which does not.</exception>
    public static LinearAlgebraRequest Read(JsonElement arguments, CalculationResultStore? store = null)
    {
        var operationName = ToolArgumentReader.ReadRequiredChoice(arguments, OPERATION, OPERATION_NAMES);
        var operation = OPERATIONS[operationName];
        var lists = ExpressionLists.ReadRequiredLists(arguments, VECTORS, "vector", VECTOR_EXPECTATION);
        var coefficients = ExpressionLists.ReadOptionalList(arguments, COEFFICIENTS, "for any operation but scale_vector and linear_combination");
        var normType = ToolArgumentReader.ReadOptionalChoice(arguments, NORM_TYPE, NORM_TYPE_NAMES, "for the usual length, and for any operation but norm and distance");

        var given = new OperationArguments(operationName);
        var takesCoefficients = operation is LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.LINEAR_COMBINATION;
        given.RefuseUnused(COEFFICIENTS, coefficients, takesCoefficients);
        given.Require(COEFFICIENTS, coefficients, takesCoefficients, "it names the numbers the vectors are multiplied by");
        given.RefuseUnused(NORM_TYPE, normType, operation is LinearAlgebraOperation.NORM or LinearAlgebraOperation.DISTANCE);

        CheckCount(operation, operationName, lists.Count);
        VectorArgument[] vectors = [..lists.Select((entries, index) => StoredResultArguments.FindVector(entries, $"Vector {index + 1}", store) is { } stored ? new VectorArgument([], stored) : new VectorArgument(entries))];
        CheckLengths(operation, vectors);
        if (coefficients is not null && coefficients.Count != vectors.Length)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes one coefficient for each vector, but argument '{COEFFICIENTS}' has {coefficients.Count:N0} and argument '{VECTORS}' has {vectors.Length:N0}."));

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
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes {expectation}, but argument '{VECTORS}' has {count:N0}."));

        if (count > MathLimits.MAX_VECTORS)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{VECTORS}' has {count:N0} vectors, but one call takes at most {MathLimits.MAX_VECTORS}."));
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
}