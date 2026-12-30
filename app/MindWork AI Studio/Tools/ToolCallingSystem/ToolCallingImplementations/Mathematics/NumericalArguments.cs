using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Reads the matrix and the vector of a numerical computation as floating-point numbers.
/// </summary>
internal static class NumericalArguments
{
    /// <summary>
    /// Reads the stored results which a call names, when the tool computes numerically with them.
    /// </summary>
    /// <param name="request">The computation, without the entries of the stored results.</param>
    /// <param name="store">The results of the conversation.</param>
    /// <param name="guardService">Filters what the file of a stored result says besides numbers.</param>
    /// <param name="reportingScope">The action the call belongs to.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The computation with the numbers of the stored results, or null when it needs their exact entries.</returns>
    /// <exception cref="ArgumentException">A stored result cannot be used.</exception>
    public static async Task<LinearAlgebraRequest?> ReadStoredAsync(LinearAlgebraRequest request, CalculationResultStore store, PromptInjectionGuardService guardService, PromptInjectionReportingScope? reportingScope, CancellationToken token)
    {
        if (request.Matrix is not { } matrix || !request.Operation.HasNumericalForm)
            return null;

        // A small matrix is computed exactly, unless there are only decimals to compute with:
        if (!request.IsAlwaysNumerical && (matrix.Stored is null || await StoredResultArguments.HasExactEntriesAsync(matrix.Stored, store, token)))
            return null;

        if (matrix.Stored is { } storedMatrix)
        {
            var numbers = NewEntriesOf(matrix, request.Operation);
            matrix = matrix with { Numbers = numbers, Origin = await StoredResultArguments.ReadNumbersAsync(storedMatrix, numbers, store, guardService, reportingScope, token) };
        }

        if (request.Vectors is not [{ Stored: { } storedVector } vector])
            return request with { Matrix = matrix };

        var rightSide = NewEntriesOf(vector, request.Operation);
        return request with { Matrix = matrix, Vectors = [vector with { Numbers = rightSide, Origin = await StoredResultArguments.ReadNumbersAsync(storedVector, rightSide, store, guardService, reportingScope, token) }] };
    }

    /// <summary>
    /// The numbers of a matrix. Those of a stored one were read before.
    /// </summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="operation">What is computed with it.</param>
    /// <exception cref="Tools.Mathematics.MathComputationException">An entry is too large for a floating-point number.</exception>
    public static NumericalEntries EntriesOf(MatrixArgument matrix, LinearAlgebraOperation operation) => matrix.Numbers ?? Filled(NewEntriesOf(matrix, operation), matrix.Rows.SelectMany(row => row));

    /// <summary>
    /// The numbers of the vector next to the matrix. Those of a stored one were read before.
    /// </summary>
    /// <param name="vector">The vector.</param>
    /// <param name="operation">What is computed with it.</param>
    /// <exception cref="Tools.Mathematics.MathComputationException">An entry is too large for a floating-point number.</exception>
    public static NumericalEntries EntriesOf(VectorArgument vector, LinearAlgebraOperation operation) => vector.Numbers ?? Filled(NewEntriesOf(vector, operation), vector.Entries);

    private static NumericalEntries NewEntriesOf(MatrixArgument matrix, LinearAlgebraOperation operation) =>
        new(matrix.RowCount, matrix.ColumnCount, position => $"{LinearAlgebraArguments.MATRIX}, row {position / matrix.ColumnCount + 1}, column {position % matrix.ColumnCount + 1}", NameOfRealOperation(operation));

    private static NumericalEntries NewEntriesOf(VectorArgument vector, LinearAlgebraOperation operation) =>
        new(vector.Length, 1, position => $"{LinearAlgebraArguments.VECTORS}, entry {position + 1} of vector 1", NameOfRealOperation(operation));

    /// <summary>
    /// The operation when it takes real numbers only and has no exact form, as NumericalEntries wants to know it.
    /// </summary>
    private static string? NameOfRealOperation(LinearAlgebraOperation operation) => operation.IsNumerical ? LinearAlgebraArguments.NameOf(operation) : null;

    private static NumericalEntries Filled(NumericalEntries entries, IEnumerable<string> texts)
    {
        foreach (var text in texts)
            entries.Add(text);

        return entries;
    }
}