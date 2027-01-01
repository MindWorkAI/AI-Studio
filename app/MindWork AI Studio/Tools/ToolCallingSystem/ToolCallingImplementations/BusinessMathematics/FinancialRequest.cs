using AIStudio.Tools.Mathematics.Finance;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// What a model asked financial_mathematics to compute, after FinancialArguments checked it.
/// </summary>
/// <param name="Operation">What to do.</param>
/// <param name="Payments">The payments.</param>
internal sealed record FinancialRequest(FinancialOperation Operation, PaymentSeries Payments)
{
    /// <summary>
    /// The equal payments which the model named instead of a list, or null. The payments say the same.
    /// </summary>
    public EqualPayments? EqualPayments { get; init; }

    /// <summary>
    /// How the days between two dates become years; null for payments without dates.
    /// </summary>
    public DayCountConvention? DayCount { get; init; }

    /// <summary>
    /// How many periods a year has; null when the result says nothing per year or the payments have dates.
    /// </summary>
    public int? PeriodsPerYear { get; init; }

    /// <summary>
    /// The discount rate as the model wrote it, a number or a formula, see RateArguments; null for an operation without one.
    /// </summary>
    public string? DiscountRate { get; init; }

    /// <summary>
    /// The payments with their times, in periods or in years.
    /// </summary>
    public IReadOnlyList<CashFlow> ToCashFlows() => this.DayCount is { } convention ? this.Payments.ByDate((start, end) => convention.YearsBetween(start, end)) : this.Payments.ByPeriod();
}