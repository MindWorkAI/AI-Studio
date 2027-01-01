using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// The repayment schedule of a loan.
/// </summary>
/// <param name="Terms">The terms it follows from.</param>
/// <param name="RegularPayment">The payment of a loan with equal payments, rounded when the terms say so, from which only the last one may differ; null for any other loan.</param>
/// <param name="Periods">The payments, one at least.</param>
public sealed record RepaymentPlan(LoanTerms Terms, EDecimal? RegularPayment, IReadOnlyList<LoanPeriod<EDecimal>> Periods)
{
    /// <summary>
    /// The last payment.
    /// </summary>
    public LoanPeriod<EDecimal> LastPeriod => this.Periods[^1];

    /// <summary>
    /// All interest together.
    /// </summary>
    public EDecimal TotalInterest => Sum(this.Periods.Select(period => period.Interest));

    /// <summary>
    /// All extra payments together, as far as they were needed.
    /// </summary>
    public EDecimal TotalExtraPayments => Sum(this.Periods.Select(period => period.ExtraPayment));

    /// <summary>
    /// Everything that is paid, extra payments included.
    /// </summary>
    public EDecimal TotalPaid => Sum(this.Periods.Select(period => period.Payment.Add(period.ExtraPayment)));

    /// <summary>
    /// Adds the payments of each year up.
    /// </summary>
    /// <param name="yearOf">The year of a payment, by its number.</param>
    /// <returns>The years in the order of the payments.</returns>
    public IReadOnlyList<RepaymentYear> SumByYear(Func<int, int> yearOf) =>
    [
        ..this.Periods.GroupBy(period => yearOf(period.Number)).Select(year => new RepaymentYear(
            year.Key,
            Sum(year.Select(period => period.Payment)),
            Sum(year.Select(period => period.Interest)),
            Sum(year.Select(period => period.Principal)),
            Sum(year.Select(period => period.ExtraPayment)),
            year.Last().ClosingBalance)),
    ];

    private static EDecimal Sum(IEnumerable<EDecimal> amounts) => amounts.Aggregate(EDecimal.Zero, (sum, amount) => sum.Add(amount));
}
