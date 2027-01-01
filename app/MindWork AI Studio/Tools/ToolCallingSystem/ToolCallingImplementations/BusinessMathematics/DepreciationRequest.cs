using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// The asset whose depreciation schedule a model asked for, after DepreciationArguments checked it.
/// </summary>
/// <param name="Cost">What the asset cost.</param>
/// <param name="ResidualValue">What is left at the end.</param>
/// <param name="UsefulLifeInMonths">The useful life in months.</param>
/// <param name="Method">How the asset loses its value.</param>
/// <param name="MonthsInFirstYear">How many months of the first year count.</param>
/// <param name="Amounts">How the amounts are rounded and written.</param>
internal sealed record DepreciationRequest(EDecimal Cost, EDecimal ResidualValue, int UsefulLifeInMonths, DepreciationMethod Method, int MonthsInFirstYear, ScheduleAmounts Amounts)
{
    /// <summary>
    /// The share of the book value which a full year takes as the model wrote it, a number or a formula, see RateArguments, or null when it follows from the residual value or the method has none.
    /// </summary>
    public string? Rate { get; init; }

    /// <summary>
    /// How much the asset was used in each year, for units of production.
    /// </summary>
    public IReadOnlyList<EDecimal> Outputs { get; init; } = [];

    /// <summary>
    /// How much the asset can be used altogether, for units of production.
    /// </summary>
    public EDecimal TotalOutput { get; init; } = EDecimal.Zero;

    /// <summary>
    /// The calendar year, or the fiscal year, in which the schedule begins, or null when nobody named it.
    /// </summary>
    public int? FirstYear { get; init; }

    /// <summary>
    /// How to name a year of the schedule: by the calendar when the first one is known, and by its number otherwise.
    /// </summary>
    /// <param name="number">The number of the year, the first one being 1.</param>
    public int NameOf(int number) => this.FirstYear is { } first ? first + number - 1 : number;
}