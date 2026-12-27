using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// One entry of a stored result.
/// </summary>
/// <param name="Values">The row it stands in.</param>
/// <param name="Position">Which entry of the result it is, from 1, row by row.</param>
/// <param name="Row">The number of its row, from 1.</param>
/// <param name="Column">The number of its column, from 1.</param>
internal sealed record ResultEntry(CalculationResultRow Values, int Position, int Row, int Column)
{
    /// <summary>
    /// The exact form; null for a missing value, and for a result which was only computed numerically.
    /// </summary>
    public string? Exact => this.Values.Exact?[this.Column - 1];

    /// <summary>
    /// The decimal; null for a missing value, and for a result with variables.
    /// </summary>
    public string? Decimal => this.Values.Decimals?[this.Column - 1];

    /// <summary>
    /// The entry as a number to compare it; null when it has no real, finite decimal, such as a complex number.
    /// </summary>
    public EDecimal? Number { get; } = MathFormatting.TryReadDecimal(Values.Decimals?[Column - 1], out var number) ? number : null;
}