using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// The asset, and how it is depreciated.
/// </summary>
/// <param name="Cost">What the asset cost, above 0.</param>
/// <param name="ResidualValue">What is left at the end, at least 0 and below the cost.</param>
/// <param name="Method">How it loses its value.</param>
public sealed record DepreciationTerms(EDecimal Cost, EDecimal ResidualValue, DepreciationMethod Method)
{
    /// <summary>
    /// The useful life in months. Units of production need none, since Outputs has every year.
    /// </summary>
    /// <remarks>
    /// Not every useful life is a number of whole years: 3% per year, a rate for buildings in German tax law, are 33 years and 4 months.
    /// </remarks>
    public int UsefulLifeInMonths { get; init; }

    /// <summary>
    /// How many months of the first year count, from 1 to 12. The others count at the end, in a year of their own.
    /// </summary>
    public int MonthsInFirstYear { get; init; } = DepreciationSchedule.MONTHS_PER_YEAR;

    /// <summary>
    /// The share of the book value which a full year takes, above 0 and up to 1. Null when a declining balance has to lead to
    /// the residual value, which is above 0 then, and for a method without such a share.
    /// </summary>
    public EDecimal? Rate { get; init; }

    /// <summary>
    /// How much the asset was used in each year, for units of production.
    /// </summary>
    public IReadOnlyList<EDecimal> Outputs { get; init; } = [];

    /// <summary>
    /// How much the asset can be used altogether, above 0, for units of production.
    /// </summary>
    public EDecimal TotalOutput { get; init; } = EDecimal.Zero;

    /// <summary>
    /// How many decimal places every amount is rounded to, e.g., 2 for cents; null when nothing is rounded.
    /// </summary>
    public int? Decimals { get; init; }
}