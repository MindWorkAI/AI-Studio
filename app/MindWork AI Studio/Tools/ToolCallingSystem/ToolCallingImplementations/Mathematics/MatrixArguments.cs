using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Reads the matrices which a model passes, and refuses whatever has no shape of a matrix.
/// </summary>
/// <remarks>
/// A matrix is a list of its rows. Models forget one of the two brackets, or send the whole list as a text, so a refusal
/// shows a matrix which is written correctly.<br/><br/>
/// Which size an operation takes depends on what it does, and which size the tool can compute with on the entries, see
/// MathLimits.MAX_ROOT_MATRIX_SIZE. Here, a matrix only has to stay within the limit for all of them.
/// </remarks>
internal static class MatrixArguments
{
    /// <summary>
    /// A matrix as a model writes it.
    /// </summary>
    public const string EXAMPLE = """[["1", "2"], ["3", "4"]]""";

    private const string ROW_EXPECTATION = $"a whole row, i.e., a list of its entries, such as {EXAMPLE} for a matrix with two rows and two columns";

    /// <summary>
    /// Reads a matrix which the model may leave out.
    /// </summary>
    /// <remarks>
    /// An empty list says the same as leaving the argument out: a tool with several kinds of arguments may ask for an empty
    /// list of one kind, so models pass one for the others as well.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="name">What a refusal calls the matrix, beginning a sentence, e.g., The matrix.</param>
    /// <param name="whenLeftOut">When to leave it out, completing "Leave it out ...".</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>The matrix, without the entries of a stored result, or null when the model left it out.</returns>
    /// <exception cref="ArgumentException">The argument is no matrix, a too large one, or names a stored result which is none.</exception>
    public static MatrixArgument? ReadOptional(JsonElement arguments, string argument, string name, string whenLeftOut, CalculationResultStore? store)
    {
        if (ExpressionLists.ReadOptionalLists(arguments, argument, "row", ROW_EXPECTATION, whenLeftOut) is not { Count: > 0 } rows)
            return null;

        var matrix = StoredResultArguments.FindMatrix(rows, name, store) is { } stored ? new MatrixArgument([], stored) : new MatrixArgument(rows);
        if (matrix.Stored is null)
            CheckShape(rows, name);

        if (Math.Max(matrix.RowCount, matrix.ColumnCount) > MathLimits.MAX_NUMBER_MATRIX_SIZE)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{name} has {matrix.RowCount:N0} rows and {matrix.ColumnCount:N0} columns, but the tool computes exactly with at most {MathLimits.MAX_NUMBER_MATRIX_SIZE} of each."));

        return matrix;
    }

    private static void CheckShape(IReadOnlyList<IReadOnlyList<string>> rows, string name)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index].Count == 0)
                throw new ArgumentException($"{name} has no entries in row {index + 1}. A matrix is a list of its rows, such as {EXAMPLE}.");

            if (rows[index].Count != rows[0].Count)
                throw new ArgumentException($"All rows of a matrix have the same number of entries, as in {EXAMPLE}. {name} has {rows[0].Count} in row 1 and {rows[index].Count} in row {index + 1}.");
        }
    }
}