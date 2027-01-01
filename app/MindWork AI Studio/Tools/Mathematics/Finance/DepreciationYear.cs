using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// One year of a depreciation schedule.
/// </summary>
/// <param name="Number">The number of the year, the first one being 1.</param>
/// <param name="Months">How many of its months count.</param>
/// <param name="OpeningValue">The book value at its start.</param>
/// <param name="Amount">The depreciation.</param>
/// <param name="ClosingValue">The book value at its end.</param>
/// <param name="IsStraightLine">Whether the year takes an even share by time, neither a share of the book value nor one of the use.</param>
public sealed record DepreciationYear(int Number, int Months, EDecimal OpeningValue, EDecimal Amount, EDecimal ClosingValue, bool IsStraightLine);