using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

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
    /// How the days between two dates become years; null for payments without dates, and for an annual percentage rate, whose law has its own way.
    /// </summary>
    public DayCountConvention? DayCount { get; init; }

    /// <summary>
    /// How many periods a year has; null when the result says nothing per year, or when the rate counts per year already.
    /// </summary>
    public int? PeriodsPerYear { get; init; }

    /// <summary>
    /// The discount rate as the model wrote it, a number or a formula, see RateArguments; null for an operation without one.
    /// </summary>
    public string? DiscountRate { get; init; }

    /// <summary>
    /// Whether the rate counts per year, not per period.
    /// </summary>
    public bool IsPerYear => this.Operation is FinancialOperation.ANNUAL_PERCENTAGE_RATE || this.Payments.FirstDate is not null;

    /// <summary>
    /// The payments with their times, in years when the rate counts per year, and otherwise in periods.
    /// </summary>
    public IReadOnlyList<CashFlow> ToCashFlows()
    {
        if (this.Operation is FinancialOperation.ANNUAL_PERCENTAGE_RATE && this.Payments.Rhythm is { } rhythm)
            return this.Payments.FirstDate is null ? this.Payments.ByPeriod(rhythm.Years) : this.Payments.ByDate((start, end) => ConsumerCreditTime.YearsBetween(start, end, rhythm));

        return this.DayCount is { } convention ? this.Payments.ByDate((start, end) => convention.YearsBetween(start, end)) : this.Payments.ByPeriod(ERational.One);
    }
}