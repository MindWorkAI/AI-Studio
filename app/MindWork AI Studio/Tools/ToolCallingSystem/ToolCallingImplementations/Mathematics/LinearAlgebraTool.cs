using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Computes with vectors and matrices, from sums and products to determinants, inverses, and eigenvalues, and solves systems
/// of linear equations.
/// </summary>
/// <remarks>
/// Models compute the entries in their heads and round on the way. This tool computes them locally and exactly, checks
/// each result, and gives its decimals, see VectorAlgebra, MatrixAlgebra, LinearSystemAlgebra, and EigenAlgebra. The
/// eigenvalues of a large matrix, singular values, condition numbers, and least squares come from the runtime, which
/// computes with floating-point numbers and says how far each of them may be off, see NumericalLinearAlgebra.<br/><br/>
/// It refuses vectors and matrices which do not fit the operation before anything is computed, see LinearAlgebraArguments.
/// Complex entries are taken only where nothing depends on how a dot product treats them, which is defined in two ways,
/// see LinearAlgebraComputation.<br/><br/>
/// A long result is stored with the chat, and the model gets its ID and rounded decimals, see CalculationResultStore. In
/// a later call, the ID stands for the exact entries.<br/><br/>
/// Like Calculate, its result holds nothing but the entries of the model and what was computed from them, so it needs no
/// prompt injection filter, and nothing leaves AI Studio. Only the entries of a stored result pass the filter, since they
/// may come from a chat which somebody imported, see StoredResultTexts. The tool belongs to the Mathematics collection,
/// see MathematicsToolCollection.
/// </remarks>
public sealed class LinearAlgebraTool(MathComputationService computationService, RustService rustService, PromptInjectionGuardService guardService, ILogger<LinearAlgebraTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(LinearAlgebraTool).Namespace, nameof(LinearAlgebraTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(LinearAlgebraTool).Namespace, nameof(LinearAlgebraTool));

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `linear_algebra` for every computation with vectors or matrices, such as a dot product, an angle, a determinant, an inverse, a rank, or eigenvalues, and for a system of linear equations with its coefficients in a matrix. It also fits a line, a polynomial, or another linear model to data. Never compute the entries yourself.";

    /// <summary>
    /// The operations which compute with decimals, for the instructions.
    /// </summary>
    private static readonly string NUMERICAL_OPERATIONS = string.Join(", ", LinearAlgebraArguments.NUMERICAL_OPERATION_NAMES[..^1].Select(name => $"`{name}`")) + $", and `{LinearAlgebraArguments.NUMERICAL_OPERATION_NAMES[^1]}`";

    /// <summary>
    /// How much of the first row of a large matrix the user reads who confirms the call.
    /// </summary>
    private const int MAX_SHOWN_ROW_LENGTH = 200;

    public string ImplementationKey => ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
        ImplementationKey = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Mathematics collection states it, see MathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}}
                                   - Pass exact entries, such as `1/3` or `sqrt(2)`, never rounded ones, such as `0.333`, and measured values with all of their digits. `vectors` and `matrix` in the result show how they were read.
                                   - A matrix is the list of its rows, e.g., `{{MatrixArguments.EXAMPLE}}`. An operation which takes matrices only gets an empty list as `vectors`.
                                   - Write a system of equations as A·x = b for `solve_linear_system`: `matrix` is A, with a row for each equation and a column for each unknown, and the only vector in `vectors` is b, the right side. `result` lists the unknowns in the order of the columns. `solutions` says whether there is `one`, `infinitely_many`, or `none`. With infinitely many, each of the `free_parameters` in the result, such as `p_1`, stands for any number; say so. A system which stands as equations, such as 2*x + y = 3, goes to `solve_system` of `compute_symbolically` instead.
                                   - `result` is the exact answer in plain syntax, and `result_latex` the same for your reply, where a vector stands as a column.
                                   - A `condition` says for which values of the variables the result holds, e.g., `not (a = 0 and b = 0)`; mention it. To learn what holds for the other values, put each of them into the entries and call the tool again.
                                   - `decimal`, or `decimals` with one for each entry, comes with a result without variables. Give it with the `digits` returned, never more. A matrix of whole numbers has none, since `result` says it all.
                                   - A result with more than {{MathLimits.MAX_ENTRIES_SHOWN_IN_FULL}} entries, or with very long ones, is stored with the chat, and `stored_result` names it by an ID, such as `r1`. The stored result keeps all exact entries and digits. With more than {{MathLimits.MAX_ENTRIES_SHOWN_IN_FULL}} entries, unless they are whole numbers or have variables, you get no `result`, only `decimals` rounded to {{MathLimits.ROUNDED_DIGITS}} digits.
                                   - To compute with a stored vector or matrix, pass its ID as the only entry, e.g., `[["r1"]]` as `vectors`, `matrix`, or `second_matrix`. The tool then takes the exact entries, so never copy the rounded ones. An `approximate` result has none: only {{NUMERICAL_OPERATIONS}} take its ID, and allow for its `error`. The result shows the ID where the entries would stand.
                                   - `characteristic_polynomial` gives det(x*I - A) for the matrix A. `polynomial_variable` names its variable, which is another one than `x` when an entry already uses that.
                                   - `eigenvalues` lists each different eigenvalue with its `multiplicity`, i.e., how often it is a root of the characteristic polynomial. A `value` is exact. `root_of` stands for all roots of a polynomial at once, each with this `multiplicity`, and `decimals` lists them. When `complete` is `false`, there are neither values nor decimals for some of them, and `issues` says why. Tell the user so, and never estimate them yourself.
                                   - `eigenvectors` gives the same list with as many independent `eigenvectors` for each eigenvalue as there are. Any multiple of one is an eigenvector as well. Next to `root_of`, the variable in their entries stands for the root, and each eigenvector has a list of `eigenvector_decimals` for each root, in the order of `decimals`. `diagonalizable` says whether there are as many independent eigenvectors as rows, over the complex numbers.
                                   - Stored eigenvectors are the columns of a matrix. The first `stored_result` holds those of each `value`, in the order of the list, and the one next to a `root_of` those of its roots, where the polynomial is 0. You then get `eigenvector_decimals` rounded to `eigenvector_digits` digits, and `eigenvectors` only when they are whole numbers or have no decimals.
                                   - An `approximate` result was computed numerically, i.e., with floating-point numbers; say so. Instead of a `result`, it has an object for each vector or matrix, such as `eigenvalues`. Its `decimals` have only digits which are certain, `digits` at most, unless `issues` says otherwise, and each may be off by `error`. 0 stands for a number which may be 0, or as small as the error. With more than {{MathLimits.MAX_ENTRIES_SHOWN_IN_FULL}} entries, each of these objects is stored under its own `stored_result`; with more than {{MathLimits.MAX_ENTRIES_SHOWN_ROUNDED}}, it has no `decimals`, so read the entries you need by this ID. Mention what `issues` says.
                                   - `eigenvalues` and `eigenvectors` compute numerically with more than {{MathLimits.MAX_NUMBER_MATRIX_SIZE}} rows, and with more than {{MathLimits.MAX_ROOT_MATRIX_SIZE}} when there are roots or values such as pi. `eigenvalues` then lists all of them, each as often as it occurs, beginning with the smallest real part, and `eigenvectors` is a matrix whose columns belong to them in this order.
                                   - `svd`, `condition_number`, and `least_squares` always compute numerically, and take real numbers only. `svd` writes the matrix as U * diag(s) * transpose(V): `singular_values` is s, beginning with the largest one, and the columns of `left_singular_vectors`, i.e., U, and of `right_singular_vectors`, i.e., V, belong to them in this order. `condition_number` is the largest singular value divided by the smallest one. When it has `at_least` instead of a `decimal`, only this bound is certain, and the matrix may be singular.
                                   - `least_squares` finds the x for which A·x comes closest to b, for example, to fit a model to data: `matrix` is A, with a row for each data point and a column for each unknown, such as a column of ones and one with the x values for a line, and the only vector in `vectors` is b, e.g., the y values. `unknowns` lists x in the order of the columns, and `residual` is the length of A·x - b, i.e., the square root of the sum of the squared differences.
                                   - `rref` gives its `pivot_columns`, counted from 1. The columns of the `result` of `null_space` are a basis, and `dimension` is their number; with 0, only the zero vector belongs to the null space, and there is no `result`.
                                   - `angle` gives the angle in radians, with `degrees` for its decimal in degrees and `degrees_exact` when that is a rational number.
                                   - `verification` says how the result was checked: `proved` for all numbers for which it has a value, `passed`, when it was only checked numerically, `failed`, or `not_possible`. Never present a result with `failed` as correct, and say when the check was `not_possible`.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
            DescriptionForLLM = "Compute with vectors and matrices locally, and solve systems of linear equations. For vectors: add, subtract, and scale them, take a dot product or cross product, and find a length, a distance, the angle between two vectors, or a projection. For matrices: add, subtract, scale, multiply, and transpose them, and find a power, trace, determinant, inverse, rank, reduced row echelon form, null space, characteristic polynomial, or its eigenvalues and eigenvectors. Fractions, roots, and variables stay exact, and each result is checked where possible. Numerically, and with the possible error of each number, it finds a singular value decomposition (SVD), a condition number, the least squares solution of linear equations, e.g., for a linear regression, and the eigenvalues of large matrices.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredEnum(LinearAlgebraArguments.OPERATION, "What to do. With vectors only: add_vectors takes two vectors or more, linear_combination one or more, scale_vector, norm, and normalize one, and subtract_vectors, dot, cross, distance, angle, and project two. subtract_vectors takes the second vector from the first one, and project projects the first vector onto the second one. dot, norm, normalize, distance, angle, and project take real entries only. With a matrix: transpose, trace, determinant, inverse, rref (the reduced row echelon form), rank, null_space, characteristic_polynomial, eigenvalues, eigenvectors, svd (the singular value decomposition), and condition_number take matrix alone, scale_matrix one coefficient as well, and power an exponent. add_matrices, subtract_matrices, and multiply_matrices take matrix and second_matrix, in this order. multiply_matrix_by_vector, solve_linear_system, and least_squares take matrix and one vector. least_squares solves a system with more equations than unknowns as closely as possible, e.g., to fit a line to data. trace, power, determinant, inverse, characteristic_polynomial, eigenvalues, and eigenvectors need as many rows as columns.", LinearAlgebraArguments.OPERATION_NAMES)
                .RequiredStringLists(LinearAlgebraArguments.VECTORS, $"The vectors in their order. Every vector is a list of its own with one string for each entry, e.g., {LinearAlgebraArguments.EXAMPLE_VECTORS} for two vectors with three entries. All vectors have the same number of entries, at most {MathLimits.MAX_VECTOR_LENGTH}, and exactly {LinearAlgebraArguments.CROSS_PRODUCT_LENGTH} for cross. One call takes at most {MathLimits.MAX_VECTORS} vectors. For solve_linear_system and least_squares, the only vector is the right side of the equations, which for least_squares may have as many entries as the matrix has rows. Pass an empty list for an operation which takes matrices only. An entry is a number or a formula. {CalculateTool.NUMBER_SYNTAX}. A list which holds only the ID of a stored vector, such as [\"r1\"], stands for that whole vector.")
                .OptionalStringArray(LinearAlgebraArguments.COEFFICIENTS, "Only for scale_vector, linear_combination, and scale_matrix, and required there: the numbers or formulas to multiply by, i.e., one for scale_vector and scale_matrix, and one for each vector, in the order of the vectors, for linear_combination.")
                .OptionalEnum(LinearAlgebraArguments.NORM_TYPE, "Only for norm and distance: how to measure the length. euclidean is the usual length, manhattan the sum of the absolute values of the entries, and maximum the largest one of them. Leave it out for euclidean.", LinearAlgebraArguments.NORM_TYPE_NAMES)
                .OptionalStringLists(LinearAlgebraArguments.MATRIX, $"Only for an operation with a matrix, and required there: the matrix as the list of its rows, e.g., {MatrixArguments.EXAMPLE} for two rows with two entries. All rows have the same number of entries, which are written as those of a vector. A matrix has at most {MathLimits.MAX_NUMBER_MATRIX_SIZE} rows and columns, and at most {MathLimits.MAX_VARIABLE_MATRIX_SIZE} when it holds roots, variables, or values such as pi. Beyond that, eigenvalues and eigenvectors take up to {MathLimits.MAX_NUMERICAL_MATRIX_SIZE} rows and columns without variables, and compute numerically. svd, condition_number, and least_squares always do, with any number of rows and columns. [[\"r1\"]] stands for the whole stored matrix with this ID.")
                .OptionalStringLists(LinearAlgebraArguments.SECOND_MATRIX, "Only for add_matrices, subtract_matrices, and multiply_matrices, and required there: the second matrix, written as matrix is. subtract_matrices takes it from matrix, and multiply_matrices computes matrix times second_matrix.")
                .OptionalInteger(LinearAlgebraArguments.EXPONENT, $"Only for power, and required there: a whole number from -{MathLimits.MAX_MATRIX_EXPONENT} to {MathLimits.MAX_MATRIX_EXPONENT}. A negative one takes the power of the inverse.")
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_LINEAR_ALGEBRA;

    // Everything is computed locally:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Linear Algebra");

    public string GetDescription() => TA("Lets the AI compute with vectors and matrices and solve systems of linear equations. For vectors, it finds sums, dot products, cross products, lengths, distances, angles, and projections; for matrices, sums, products, powers, determinants, inverses, ranks, eigenvalues, and eigenvectors. Results stay exact and are checked where possible, right on your computer. For measured values and large matrices, the AI gets approximate numbers, for example, for a line of best fit or for singular values, and learns how accurate they are.");

    /// <inheritdoc />
    /// <remarks>
    /// Shows the entries as the model wrote them: reading them as mathematics takes the computation service, which no
    /// confirmation should wait for. The entries of a stored result are read all the same, since a file which cannot be
    /// used is a reason to refuse the call.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = await LinearAlgebraArguments.ReadAsync(arguments, context.CalculationResults, guardService, context.PromptInjectionScope, token);
        return request.Matrix is { } matrix
            ? new([DescribeWithMatrix(request, matrix)])
            : new(DescribeWithVectors(request));
    }

    /// <summary>
    /// Says what a computation with vectors is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The computation, as LinearAlgebraArguments read it.</param>
    private static List<ToolCallSentence> DescribeWithVectors(LinearAlgebraRequest request)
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

        return sentences;
    }

    /// <summary>
    /// Says what a computation with a matrix is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The computation, as LinearAlgebraArguments read it, which hands over the second matrix, the vector, and the coefficient of every operation that takes one.</param>
    /// <param name="matrix">The matrix of the computation.</param>
    private static ToolCallSentence DescribeWithMatrix(LinearAlgebraRequest request, MatrixArgument matrix)
    {
        // Thousands of numbers would hide what the call does:
        if (request.IsTooLargeForExactness && matrix.Stored is null)
            return DescribeWithLargeMatrix(request, matrix);

        var first = ToolCallValue.Of(matrix.Description);
        return request.Operation switch
        {
            LinearAlgebraOperation.ADD_MATRICES => new(TB("The AI wants to add the matrices '{0}' and '{1}'."), [first, Second()]),
            LinearAlgebraOperation.SUBTRACT_MATRICES => new(TB("The AI wants to subtract the matrix '{0}' from the matrix '{1}'."), [Second(), first]),
            LinearAlgebraOperation.SCALE_MATRIX => new(TB("The AI wants to multiply the matrix '{0}' by '{1}'."), [first, ToolCallValue.Of(request.Coefficients[0])]),
            LinearAlgebraOperation.MULTIPLY_MATRICES => new(TB("The AI wants to multiply the matrices '{0}' and '{1}', in this order."), [first, Second()]),
            LinearAlgebraOperation.MULTIPLY_MATRIX_BY_VECTOR => new(TB("The AI wants to multiply the matrix '{0}' by the vector '{1}'."), [first, Vector()]),
            LinearAlgebraOperation.TRANSPOSE => new(TB("The AI wants to swap the rows and columns of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.TRACE => new(TB("The AI wants to calculate the trace of the matrix '{0}', i.e., the sum of its diagonal entries."), [first]),
            LinearAlgebraOperation.POWER => new(TB("The AI wants to raise the matrix '{0}' to the power of '{1}'."), [first, ToolCallValue.Of(request.Exponent)]),
            LinearAlgebraOperation.DETERMINANT => new(TB("The AI wants to calculate the determinant of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.INVERSE => new(TB("The AI wants to calculate the inverse of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.RREF => new(TB("The AI wants to bring the matrix '{0}' into its reduced row echelon form."), [first]),
            LinearAlgebraOperation.RANK => new(TB("The AI wants to calculate the rank of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.NULL_SPACE => new(TB("The AI wants to calculate the null space of the matrix '{0}', i.e., all vectors which it turns into zero."), [first]),
            LinearAlgebraOperation.CHARACTERISTIC_POLYNOMIAL => new(TB("The AI wants to calculate the characteristic polynomial of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.EIGENVALUES => new(TB("The AI wants to calculate the eigenvalues of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.EIGENVECTORS => new(TB("The AI wants to calculate the eigenvectors of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.SINGULAR_VALUE_DECOMPOSITION => new(TB("The AI wants to calculate the singular value decomposition of the matrix '{0}'."), [first]),
            LinearAlgebraOperation.CONDITION_NUMBER => new(TB("The AI wants to calculate the condition number of the matrix '{0}', i.e., how strongly errors in its entries can grow."), [first]),
            LinearAlgebraOperation.LEAST_SQUARES => new(TB("The AI wants to solve the system of linear equations with the coefficients '{0}' and the right side '{1}' as closely as possible, using the method of least squares."), [first, ToolCallValue.Of(request.Vectors[0].Description.Shorten(MAX_SHOWN_ROW_LENGTH))]),
            _ => new ToolCallSentence(TB("The AI wants to solve the system of linear equations with the coefficients '{0}' and the right side '{1}'."), [first, Vector()]),
        };

        ToolCallValue Second() => ToolCallValue.Of(request.SecondMatrix!.Description);

        ToolCallValue Vector() => ToolCallValue.Of(request.Vectors[0].Description);
    }

    /// <summary>
    /// Says what a computation with a large matrix is about to do. Its size and how it begins tell the user which one it is.
    /// </summary>
    private static ToolCallSentence DescribeWithLargeMatrix(LinearAlgebraRequest request, MatrixArgument matrix)
    {
        ToolCallValue[] values = [ToolCallValue.Of(matrix.RowCount), ToolCallValue.Of(matrix.ColumnCount), ToolCallValue.Of(string.Join(", ", matrix.Rows[0]).Shorten(MAX_SHOWN_ROW_LENGTH))];
        return request.Operation switch
        {
            LinearAlgebraOperation.EIGENVALUES => new(TB("The AI wants to calculate the eigenvalues of a matrix with {0} rows and {1} columns, whose first row is '{2}'."), values),
            LinearAlgebraOperation.EIGENVECTORS => new(TB("The AI wants to calculate the eigenvectors of a matrix with {0} rows and {1} columns, whose first row is '{2}'."), values),
            LinearAlgebraOperation.SINGULAR_VALUE_DECOMPOSITION => new(TB("The AI wants to calculate the singular value decomposition of a matrix with {0} rows and {1} columns, whose first row is '{2}'."), values),
            LinearAlgebraOperation.CONDITION_NUMBER => new(TB("The AI wants to calculate the condition number of a matrix with {0} rows and {1} columns, whose first row is '{2}', i.e., how strongly errors in its entries can grow."), values),
            LinearAlgebraOperation.LEAST_SQUARES when request.Vectors[0].Stored is { } rightSide => new(TB("The AI wants to solve {0} linear equations with {1} unknowns as closely as possible, using the method of least squares. The first equation has the coefficients '{2}', and the right sides are the stored result '{3}'."), [..values, ToolCallValue.Of(rightSide.Id)]),
            _ => new ToolCallSentence(TB("The AI wants to solve {0} linear equations with {1} unknowns as closely as possible, using the method of least squares. The first equation has the coefficients '{2}' and the right side '{3}'."), [..values, ToolCallValue.Of(request.Vectors[0].Entries[0].Shorten(MAX_SHOWN_ROW_LENGTH))]),
        };
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = await LinearAlgebraArguments.ReadAsync(arguments, context.CalculationResults, guardService, context.PromptInjectionScope, token);
        ILinearAlgebraAnswer? numericalAnswer = await new NumericalLinearAlgebra(request, computationService, rustService, logger).TryComputeAsync(token);
        var answer = numericalAnswer ?? await computationService.ComputeAsync(computationToken => new LinearAlgebraComputation(request, logger, computationToken).Compute(), token);
        NewCalculationResult[] parts = [..answer.ToNewResults(context.ToolCallId)];
        if (context.CalculationResults is not { } store || parts.Length == 0)
            return new() { JsonContent = answer.ToJson([]) };

        if (answer.Verification is SymbolicVerification.FAILED)
            return new() { JsonContent = answer.ToJson([], "The result was not stored, since it failed its check, so no ID names it.") };

        var receipts = new List<CalculationResultReceipt>();
        foreach (var part in parts)
            receipts.Add(await store.StoreAsync(part, token));

        return new() { JsonContent = answer.ToJson(receipts), StoredResults = [..receipts.Select(receipt => receipt.Result).OfType<StoredCalculationResult>()] };
    }
}