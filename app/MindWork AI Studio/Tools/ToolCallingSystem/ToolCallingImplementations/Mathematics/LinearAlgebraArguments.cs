using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Reads the arguments of a call of linear_algebra, and refuses whatever does not fit its operation.
/// </summary>
/// <remarks>
/// The schema can only say which arguments are optional, and some providers do not hold a model to it. So this class checks
/// everything about the arguments which needs no mathematics, before anybody confirms the call and before anything is
/// computed.<br/><br/>
/// An operation with matrices needs no vectors most of the time, but the schema requires them, so the model passes an empty
/// list there. Many models then pass one for the other lists as well, so an empty list of coefficients or rows counts as
/// left out.
/// </remarks>
internal static class LinearAlgebraArguments
{
    public const string OPERATION = "operation";
    public const string VECTORS = "vectors";
    public const string COEFFICIENTS = "coefficients";
    public const string NORM_TYPE = "norm_type";
    public const string MATRIX = "matrix";
    public const string SECOND_MATRIX = "second_matrix";
    public const string EXPONENT = "exponent";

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
        ["add_matrices"] = LinearAlgebraOperation.ADD_MATRICES,
        ["subtract_matrices"] = LinearAlgebraOperation.SUBTRACT_MATRICES,
        ["scale_matrix"] = LinearAlgebraOperation.SCALE_MATRIX,
        ["multiply_matrices"] = LinearAlgebraOperation.MULTIPLY_MATRICES,
        ["multiply_matrix_by_vector"] = LinearAlgebraOperation.MULTIPLY_MATRIX_BY_VECTOR,
        ["transpose"] = LinearAlgebraOperation.TRANSPOSE,
        ["trace"] = LinearAlgebraOperation.TRACE,
        ["power"] = LinearAlgebraOperation.POWER,
        ["determinant"] = LinearAlgebraOperation.DETERMINANT,
        ["inverse"] = LinearAlgebraOperation.INVERSE,
        ["rref"] = LinearAlgebraOperation.RREF,
        ["rank"] = LinearAlgebraOperation.RANK,
        ["null_space"] = LinearAlgebraOperation.NULL_SPACE,
        ["solve_linear_system"] = LinearAlgebraOperation.SOLVE_LINEAR_SYSTEM,
        ["characteristic_polynomial"] = LinearAlgebraOperation.CHARACTERISTIC_POLYNOMIAL,
        ["eigenvalues"] = LinearAlgebraOperation.EIGENVALUES,
        ["eigenvectors"] = LinearAlgebraOperation.EIGENVECTORS,
        ["svd"] = LinearAlgebraOperation.SINGULAR_VALUE_DECOMPOSITION,
        ["condition_number"] = LinearAlgebraOperation.CONDITION_NUMBER,
        ["least_squares"] = LinearAlgebraOperation.LEAST_SQUARES,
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
    /// The operations which take a matrix too large for an exact computation, as the model names them.
    /// </summary>
    public static readonly string[] NUMERICAL_OPERATION_NAMES = [..OPERATIONS.Where(pair => pair.Value.HasNumericalForm).Select(pair => pair.Key)];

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
        if (store is null || !request.StoredResults.Any())
            return request;

        if (await NumericalArguments.ReadStoredAsync(request, store, guardService, reportingScope, token) is { } numericalRequest)
            return numericalRequest;

        // The same result may stand for several arguments, but its file is read once:
        var results = new Dictionary<string, StoredResultEntries>(StringComparer.Ordinal);
        foreach (var stored in request.StoredResults.DistinctBy(stored => stored.Id))
            results.Add(stored.Id, await StoredResultArguments.ReadEntriesAsync(stored, $"Only {string.Join(", ", NUMERICAL_OPERATION_NAMES[..^1])}, and {NUMERICAL_OPERATION_NAMES[^1]} compute with decimals.", store, guardService, reportingScope, token));

        var complete = request with
        {
            Vectors = [..request.Vectors.Select(vector => vector.Stored is { } stored ? vector with { Entries = results[stored.Id].VectorEntries, Origin = results[stored.Id].Origin } : vector)],
            Matrix = WithEntries(request.Matrix, results),
            SecondMatrix = WithEntries(request.SecondMatrix, results),
        };

        CheckInputLength(complete);
        return complete;
    }

    /// <summary>
    /// Reads the arguments, and refuses each one which the operation does not use, and vectors and matrices which do not fit it.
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
        var coefficients = ExpressionLists.ReadOptionalList(arguments, COEFFICIENTS, "for any operation but scale_vector, linear_combination, and scale_matrix") is { Count: > 0 } factors ? factors : null;
        var normType = ToolArgumentReader.ReadOptionalChoice(arguments, NORM_TYPE, NORM_TYPE_NAMES, "for the usual length, and for any operation but norm and distance");
        var matrix = MatrixArguments.ReadOptional(arguments, MATRIX, "The matrix", "for any operation with vectors only", store);
        var secondMatrix = MatrixArguments.ReadOptional(arguments, SECOND_MATRIX, "The second matrix", "for any operation but add_matrices, subtract_matrices, and multiply_matrices", store);
        var exponent = ToolArgumentReader.ReadOptionalInt(arguments, EXPONENT, -MathLimits.MAX_MATRIX_EXPONENT, MathLimits.MAX_MATRIX_EXPONENT, "for any operation but power");

        var given = new OperationArguments(operationName);
        given.RefuseUnused(MATRIX, matrix, operation.TakesMatrix);
        given.Require(MATRIX, matrix, operation.TakesMatrix, $"it is the list of the rows of the matrix, such as {MatrixArguments.EXAMPLE}");
        given.RefuseUnused(SECOND_MATRIX, secondMatrix, operation.TakesSecondMatrix);
        given.Require(SECOND_MATRIX, secondMatrix, operation.TakesSecondMatrix, $"it is the list of the rows of the second matrix, such as {MatrixArguments.EXAMPLE}");
        given.RefuseUnused(EXPONENT, exponent, operation is LinearAlgebraOperation.POWER);
        given.Require(EXPONENT, exponent, operation is LinearAlgebraOperation.POWER, "it names the power of the matrix");
        given.RefuseUnused(COEFFICIENTS, coefficients, operation.TakesCoefficients);
        given.Require(COEFFICIENTS, coefficients, operation.TakesCoefficients, operation.TakesMatrix ? "it names the number the matrix is multiplied by" : "it names the numbers the vectors are multiplied by");
        given.RefuseUnused(NORM_TYPE, normType, operation.TakesNorm);

        MatrixArguments.CheckSize(matrix, "The matrix", operation);
        MatrixArguments.CheckSize(secondMatrix, "The second matrix", operation);
        CheckCount(operation, operationName, lists.Count);
        VectorArgument[] vectors = [..lists.Select((entries, index) => StoredResultArguments.FindVector(entries, $"Vector {index + 1}", store) is { } stored ? new VectorArgument([], stored) : new VectorArgument(entries))];
        CheckLengths(operation, vectors);
        if (operation is LinearAlgebraOperation.SCALE_MATRIX && coefficients is { Count: > 1 })
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes a single coefficient, but argument '{COEFFICIENTS}' has {coefficients.Count:N0}."));

        if (!operation.TakesMatrix && coefficients is not null && coefficients.Count != vectors.Length)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes one coefficient for each vector, but argument '{COEFFICIENTS}' has {coefficients.Count:N0} and argument '{VECTORS}' has {vectors.Length:N0}."));

        var request = new LinearAlgebraRequest(operation, vectors, coefficients ?? [], normType is null ? VectorNorm.EUCLIDEAN : NORM_TYPES[normType])
        {
            Matrix = matrix,
            SecondMatrix = secondMatrix,
            Exponent = exponent ?? 1,
        };

        if (matrix is not null)
            CheckSizes(operationName, request, matrix);

        CheckInputLength(request);
        return request;
    }

    private static MatrixArgument? WithEntries(MatrixArgument? matrix, Dictionary<string, StoredResultEntries> results) =>
        matrix?.Stored is { } stored ? matrix with { Rows = results[stored.Id].Rows, Origin = results[stored.Id].Origin } : matrix;

    private static void CheckCount(LinearAlgebraOperation operation, string operationName, int count)
    {
        var expectation = operation switch
        {
            LinearAlgebraOperation.ADD_VECTORS => count >= 2 ? null : "at least two vectors",
            LinearAlgebraOperation.LINEAR_COMBINATION => count >= 1 ? null : "at least one vector",
            LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.NORM or LinearAlgebraOperation.NORMALIZE => count == 1 ? null : "exactly one vector",
            _ when operation.TakesMatrixAndVector => count == 1 ? null : "exactly one vector",
            _ when operation.TakesMatrix => count == 0 ? null : "no vectors",
            _ => count == 2 ? null : "exactly two vectors",
        };

        if (expectation is not null)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The operation '{operationName}' takes {expectation}, but argument '{VECTORS}' has {count:N0}."));

        if (count > MathLimits.MAX_VECTORS)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{VECTORS}' has {count:N0} vectors, but one call takes at most {MathLimits.MAX_VECTORS}."));
    }

    private static void CheckLengths(LinearAlgebraOperation operation, IReadOnlyList<VectorArgument> vectors)
    {
        for (var index = 0; index < vectors.Count; index++)
        {
            var length = vectors[index].Length;
            if (length == 0)
                throw new ArgumentException($"Vector {index + 1} has no entries.");

            // The right side of least_squares has an entry for each row of the matrix, whose size has a limit of its own:
            if (length > MathLimits.MAX_VECTOR_LENGTH && operation is not LinearAlgebraOperation.LEAST_SQUARES)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Vector {index + 1} has {length:N0} entries, but a vector has at most {MathLimits.MAX_VECTOR_LENGTH}."));

            if (length != vectors[0].Length)
                throw new ArgumentException($"All vectors must have the same number of entries, but vector 1 has {vectors[0].Length} and vector {index + 1} has {length}.");

            if (operation is LinearAlgebraOperation.CROSS && length != CROSS_PRODUCT_LENGTH)
                throw new ArgumentException($"A cross product takes vectors with exactly {CROSS_PRODUCT_LENGTH} entries, but vector {index + 1} has {length}.");
        }
    }

    /// <summary>
    /// Refuses a matrix whose size does not fit the operation, or the second matrix or the vector next to it.
    /// </summary>
    private static void CheckSizes(string operationName, LinearAlgebraRequest request, MatrixArgument matrix)
    {
        var size = $"but the matrix has {matrix.RowCount} rows and {matrix.ColumnCount} columns";
        if (request.Operation.TakesSquareMatrix && !matrix.IsSquare)
            throw new ArgumentException($"The operation '{operationName}' takes a matrix with as many rows as columns, {size}.");

        if (request.SecondMatrix is { } second)
        {
            var isProduct = request.Operation is LinearAlgebraOperation.MULTIPLY_MATRICES;
            if (isProduct ? second.RowCount != matrix.ColumnCount : second.RowCount != matrix.RowCount || second.ColumnCount != matrix.ColumnCount)
                throw new ArgumentException($"The operation '{operationName}' takes {(isProduct ? "a second matrix with as many rows as the matrix has columns" : "two matrices of the same size")}, {size}, and the second matrix has {second.RowCount} rows and {second.ColumnCount} columns.");
        }

        if (request.Operation.TakesMatrixAndVector)
        {
            var isProduct = request.Operation is LinearAlgebraOperation.MULTIPLY_MATRIX_BY_VECTOR;
            var length = request.Vectors[0].Length;
            if (length != (isProduct ? matrix.ColumnCount : matrix.RowCount))
                throw new ArgumentException($"The operation '{operationName}' takes a vector with one entry for each {(isProduct ? "column" : "row")} of the matrix, {size}, and the vector has {length} entries.");
        }
    }

    /// <summary>
    /// Refuses entries which are too long together. Those of a stored result count once its file was read, but not for a numerical computation, which reads them as numbers.
    /// </summary>
    private static void CheckInputLength(LinearAlgebraRequest request)
    {
        var written = request.Coefficients.Sum(coefficient => (long)coefficient.Length);
        var stored = 0L;
        foreach (var vector in request.Vectors)
            Count(vector.Entries, vector.Stored);

        foreach (var matrix in request.Matrices)
            Count(matrix.Rows.SelectMany(row => row), matrix.Stored);

        // Nobody computes with vectors as long as the matrices of a chat may get, and checking the result takes longer with each digit:
        if (request.Matrix is null)
        {
            written += stored;
            stored = 0;
        }

        var limit = request switch
        {
            { Matrix: null } => MathLimits.MAX_VECTOR_INPUT_LENGTH,
            { IsAlwaysNumerical: true } => MathLimits.MAX_NUMERICAL_INPUT_LENGTH,
            _ => MathLimits.MAX_MATRIX_INPUT_LENGTH,
        };

        if (written > limit)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"All entries and coefficients together have {written:N0} characters, but at most {limit:N0} are read."));

        // Reading a decimal takes no time, but computing a formula does:
        if (request.IsAlwaysNumerical)
        {
            var formulas = request.Matrix!.Rows.Concat(request.Vectors.Select(vector => vector.Entries)).SelectMany(row => row).Where(entry => !NumericalEntries.IsPlainNumber(entry)).Distinct(StringComparer.Ordinal).Sum(entry => (long)entry.Length);
            if (formulas > MathLimits.MAX_MATRIX_INPUT_LENGTH)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The entries which are neither decimals nor fractions of integers have {formulas:N0} characters together, equal ones counted once, but at most {MathLimits.MAX_MATRIX_INPUT_LENGTH:N0} are read."));
        }

        if (stored > MathLimits.MAX_STORED_INPUT_LENGTH)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The entries of the stored results have {stored:N0} characters together, each result counted as often as it is used, but at most {MathLimits.MAX_STORED_INPUT_LENGTH:N0} are read."));

        return;

        void Count(IEnumerable<string> entries, StoredCalculationResult? source)
        {
            var length = entries.Sum(entry => (long)entry.Length);
            if (source is null)
                written += length;
            else
                stored += length;
        }
    }
}