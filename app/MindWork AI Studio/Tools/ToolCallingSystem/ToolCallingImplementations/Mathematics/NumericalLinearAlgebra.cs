using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Carries out a call of linear_algebra with floating-point numbers, when its matrix is too large for an exact computation.
/// </summary>
/// <remarks>
/// The runtime computes, which takes seconds for a large matrix. MathComputationService only reads the entries which are
/// formulas: waiting for the runtime in there would keep every other calculation waiting as well.
/// </remarks>
/// <param name="request">The computation, with the entries of the stored results it names.</param>
/// <param name="computationService">Reads the entries which are formulas.</param>
/// <param name="rustService">Computes.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
internal sealed class NumericalLinearAlgebra(LinearAlgebraRequest request, MathComputationService computationService, RustService rustService, ILogger logger)
{
    /// <summary>
    /// The share of an eigenvector which may be uncertain. Beyond it, even the first digit of its largest entry can be wrong.
    /// </summary>
    private const double MAX_VECTOR_ERROR = 0.1;

    /// <summary>
    /// Carries out the operation, unless it is one for an exact computation.
    /// </summary>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>What the model gets to know, before the result is stored, or null for a matrix with which the tool computes exactly.</returns>
    /// <exception cref="MathComputationException">An entry cannot be read, or there is no result which is right for certain.</exception>
    public async Task<NumericalAnswer?> TryComputeAsync(CancellationToken token)
    {
        if (!request.Operation.HasNumericalForm || request.Matrix is not { } matrix || Math.Max(matrix.RowCount, matrix.ColumnCount) <= MathLimits.MAX_ROOT_MATRIX_SIZE)
            return null;

        var entries = Read(matrix);
        if (!request.IsTooLargeForExactness && (!entries.HasFormulas || !await computationService.ComputeAsync(this.HasRootsOnly, token)))
            return null;

        var numbers = entries.HasFormulas ? await computationService.ComputeAsync(entries.ToMatrix, token) : entries.ToMatrix(token);
        var withVectors = request.Operation is LinearAlgebraOperation.EIGENVECTORS;
        var response = await rustService.ComputeWithMatrixAsync(new(NumericalLinearAlgebraOperation.EIGENVALUES, numbers, WithVectors: withVectors), token);
        return this.AnswerOf(ResultOf(response, response.Eigenvalues));
    }

    private static NumericalEntries Read(MatrixArgument matrix)
    {
        var entries = new NumericalEntries(matrix.RowCount, matrix.ColumnCount, position => $"{LinearAlgebraArguments.MATRIX}, row {position / matrix.ColumnCount + 1}, column {position % matrix.ColumnCount + 1}");
        foreach (var entry in matrix.Rows.SelectMany(row => row))
            entries.Add(entry);

        return entries;
    }

    /// <summary>
    /// Whether roots or values such as pi are what keeps the tool from computing exactly. With variables, there is no numerical result either.
    /// </summary>
    private bool HasRootsOnly(CancellationToken token)
    {
        IReadOnlyList<Entity>[] rows = [..request.Matrix!.Rows.Select((row, rowIndex) => (IReadOnlyList<Entity>)[..row.Select((entry, column) => EntryReader.Read(entry, $"{LinearAlgebraArguments.MATRIX}, row {rowIndex + 1}, column {column + 1}"))])];
        return new MatrixWorkspace(Domain.Complex, new(), [], logger, token).KindOf(rows) is MatrixEntryKind.ROOTS;
    }

    private static T ResultOf<T>(NumericalLinearAlgebraResponse response, T? result) where T : class => response switch
    {
        { Success: false } => throw new MathComputationException("The tool could not carry out the numerical computation because of an internal error."),
        { Failure: NumericalFailure.OUT_OF_RANGE } => throw new MathComputationException("The numerical result has values above 1.8e308, the largest number the tool takes in a numerical computation."),
        { Failure: NumericalFailure.NONE } when result is not null => result,
        _ => throw new MathComputationException("The numerical result did not pass its check, so there is none which is right for certain."),
    };

    private NumericalAnswer AnswerOf(NumericalEigenvalues found)
    {
        if (found.Vectors is not null)
            found = found with { VectorErrors = [..found.VectorErrors.Select(error => error is <= MAX_VECTOR_ERROR ? error : null)] };

        var values = NumericalPart.OfVector("eigenvalues", found.Real, found.Imaginary, found.Errors);
        NumericalPart[] parts = found.Vectors is null ? [values] : [values, NumericalPart.OfColumns("eigenvectors", found.Vectors, found.VectorErrors)];
        return new(LinearAlgebraArguments.NameOf(request.Operation), this.DescribeQuestion(), parts, [..request.Origins], [..NumericalEigenvalueIssues.Describe(found, values)]);
    }

    /// <summary>
    /// Says what was computed. A large matrix is not repeated, but its size shows the model whether every row arrived.
    /// </summary>
    private JsonObject DescribeQuestion()
    {
        var matrix = request.Matrix!;
        var question = new JsonObject { ["operation"] = LinearAlgebraArguments.NameOf(request.Operation) };
        if (matrix.Stored is { } stored)
            question[LinearAlgebraArguments.MATRIX] = stored.Id;

        question["row_count"] = matrix.RowCount;
        question["column_count"] = matrix.ColumnCount;
        return question;
    }
}