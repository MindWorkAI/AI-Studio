using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// The depreciation schedule of an asset.
/// </summary>
/// <param name="Terms">The terms it follows from.</param>
/// <param name="Rate">The share of the book value which a full year takes, which the terms name or which follows from the residual value; null for a method without one.</param>
/// <param name="Years">The years, one at least.</param>
public sealed record DepreciationPlan(DepreciationTerms Terms, EDecimal? Rate, IReadOnlyList<DepreciationYear> Years)
{
    /// <summary>
    /// The book value at the end.
    /// </summary>
    public EDecimal ClosingValue => this.Years[^1].ClosingValue;

    /// <summary>
    /// What was depreciated altogether.
    /// </summary>
    public EDecimal TotalAmount => this.Years.Aggregate(EDecimal.Zero, (sum, year) => sum.Add(year.Amount));
}