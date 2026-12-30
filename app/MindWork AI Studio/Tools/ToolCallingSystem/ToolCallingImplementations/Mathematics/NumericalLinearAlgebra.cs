using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Carries out a call of linear_algebra with floating-point numbers, when its operation has no exact form, or its matrix is too large for it.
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
    /// The operation when it takes real numbers only and has no exact form, as NumericalEntries wants to know it.
    /// </summary>
    private readonly string? realOperation = request.Operation.IsNumerical ? LinearAlgebraArguments.NameOf(request.Operation) : null;

    /// <summary>
    /// Carries out the operation, unless it is one for an exact computation.
    /// </summary>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>What the model gets to know, before the result is stored, or null for a computation which the tool does exactly.</returns>
    /// <exception cref="MathComputationException">An entry cannot be read, or there is no result which is right for certain.</exception>
    public async Task<NumericalAnswer?> TryComputeAsync(CancellationToken token)
    {
        if (!request.Operation.HasNumericalForm || request.Matrix is not { } matrix)
            return null;

        if (!request.IsAlwaysNumerical && Math.Max(matrix.RowCount, matrix.ColumnCount) <= MathLimits.MAX_ROOT_MATRIX_SIZE)
            return null;

        var entries = this.Read(matrix);
        if (!request.IsAlwaysNumerical && (!entries.HasFormulas || !await computationService.ComputeAsync(this.HasRootsOnly, token)))
            return null;

        var rightSide = request.Operation is LinearAlgebraOperation.LEAST_SQUARES ? this.Read(request.Vectors[0]) : null;
        var numbers = entries.HasFormulas || rightSide is { HasFormulas: true }
            ? await computationService.ComputeAsync(computationToken => this.RequestOf(entries, rightSide, computationToken), token)
            : this.RequestOf(entries, rightSide, token);

        var response = await rustService.ComputeWithMatrixAsync(numbers, token);
        var writer = new NumericalAnswerWriter(request);
        return numbers.Operation switch
        {
            NumericalLinearAlgebraOperation.EIGENVALUES => writer.Write(ResultOf(response, response.Eigenvalues)),
            NumericalLinearAlgebraOperation.LEAST_SQUARES => writer.Write(ResultOf(response, response.LeastSquares)),
            _ => writer.Write(ResultOf(response, response.SingularValues)),
        };
    }

    private NumericalEntries Read(MatrixArgument matrix)
    {
        var entries = new NumericalEntries(matrix.RowCount, matrix.ColumnCount, position => $"{LinearAlgebraArguments.MATRIX}, row {position / matrix.ColumnCount + 1}, column {position % matrix.ColumnCount + 1}", this.realOperation);
        foreach (var entry in matrix.Rows.SelectMany(row => row))
            entries.Add(entry);

        return entries;
    }

    private NumericalEntries Read(VectorArgument vector)
    {
        var entries = new NumericalEntries(vector.Length, 1, position => $"{LinearAlgebraArguments.VECTORS}, entry {position + 1} of vector 1", this.realOperation);
        foreach (var entry in vector.Entries)
            entries.Add(entry);

        return entries;
    }

    private NumericalLinearAlgebraRequest RequestOf(NumericalEntries matrix, NumericalEntries? rightSide, CancellationToken token) => request.Operation switch
    {
        LinearAlgebraOperation.EIGENVALUES => new(NumericalLinearAlgebraOperation.EIGENVALUES, matrix.ToMatrix(token)),
        LinearAlgebraOperation.EIGENVECTORS => new(NumericalLinearAlgebraOperation.EIGENVALUES, matrix.ToMatrix(token), WithVectors: true),
        LinearAlgebraOperation.LEAST_SQUARES => new(NumericalLinearAlgebraOperation.LEAST_SQUARES, matrix.ToMatrix(token), rightSide?.ToMatrix(token)),
        _ => new(NumericalLinearAlgebraOperation.SINGULAR_VALUES, matrix.ToMatrix(token), WithVectors: request.Operation is LinearAlgebraOperation.SINGULAR_VALUE_DECOMPOSITION),
    };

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
}