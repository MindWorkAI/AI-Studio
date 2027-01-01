using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// The loan whose repayment schedule a model asked for, after AmortizationArguments checked it.
/// </summary>
/// <param name="LoanAmount">The amount of the loan.</param>
/// <param name="AnnualRate">The nominal interest rate per year as the model wrote it, a number or a formula, see RateArguments.</param>
/// <param name="PeriodsPerYear">How many payments a year has.</param>
/// <param name="Repayment">How the payments repay the loan.</param>
/// <param name="Timing">When each payment is due.</param>
/// <param name="Amounts">How the amounts are rounded and written.</param>
internal sealed record AmortizationRequest(EDecimal LoanAmount, string AnnualRate, int PeriodsPerYear, RepaymentKind Repayment, PaymentTiming Timing, ScheduleAmounts Amounts)
{
    /// <summary>
    /// How many payments there are, or null when they go on until the loan is paid off.
    /// </summary>
    public int? NumberOfPayments { get; init; }

    /// <summary>
    /// The amount of each payment, or null when it follows from the other arguments.
    /// </summary>
    public EDecimal? Payment { get; init; }

    /// <summary>
    /// The part of the loan which the payments of the first year would repay without the interest saved, as the model wrote it, or null when nobody named it.
    /// </summary>
    public string? InitialRepaymentRate { get; init; }

    /// <summary>
    /// When the first payment is due, or null when nobody named a date.
    /// </summary>
    public DateOnly? FirstPaymentDate { get; init; }

    /// <summary>
    /// What is repaid in addition, by the number of the payment together with which it is due.
    /// </summary>
    public IReadOnlyDictionary<int, EDecimal> ExtraPayments { get; init; } = new Dictionary<int, EDecimal>();

    /// <summary>
    /// When a payment is due, or null when nobody named a date.
    /// </summary>
    /// <param name="number">The number of the payment, the first one being 1.</param>
    public DateOnly? DateOf(int number) => this.FirstPaymentDate is { } first && PaymentRhythm.TryOf(this.PeriodsPerYear, out var rhythm) ? rhythm.DateOf(first, number - 1) : null;
}