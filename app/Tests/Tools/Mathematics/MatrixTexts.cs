using System.Globalization;

using AIStudio.Tools.Mathematics;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Writes and reads the matrices of the tests: bars separate the rows, and semicolons the entries of a row.
/// </summary>
internal static class MatrixTexts
{
    /// <summary>
    /// Reads a matrix. Call it inside a computation of MathComputationService.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Entity>> Read(string matrix) => [..matrix.Split('|').Select(row => (IReadOnlyList<Entity>)[..row.Split(';').Select(entry => VectorEntryReader.Read(entry, "matrix"))])];

    /// <summary>
    /// Writes a matrix whose entries follow from their row and column, both counted from 0.
    /// </summary>
    public static string Of(int rows, int columns, Func<int, int, string> entryAt) => string.Join('|', Enumerable.Range(0, rows).Select(row => string.Join(';', Enumerable.Range(0, columns).Select(column => entryAt(row, column)))));

    /// <summary>
    /// Writes a matrix of integers which follow from their row and column, both counted from 0.
    /// </summary>
    public static string OfIntegers(int rows, int columns, Func<int, int, int> entryAt) => Of(rows, columns, (row, column) => entryAt(row, column).ToString(CultureInfo.InvariantCulture));
}