using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// What a borrower and a lender agree on, as far as the repayment schedule depends on it.
/// </summary>
/// <param name="Amount">The amount of the loan, above 0.</param>
/// <param name="AnnualRate">The nominal interest rate per year as a fraction. A period takes its part of it, such as a twelfth.</param>
/// <param name="PeriodsPerYear">How many payments a year has.</param>
/// <param name="Repayment">How the payments repay the loan.</param>
/// <param name="Timing">Whether each payment is due at the end or at the beginning of its period.</param>
public sealed record LoanTerms(EDecimal Amount, EDecimal AnnualRate, int PeriodsPerYear, RepaymentKind Repayment, PaymentTiming Timing)
{
    /// <summary>
    /// How many payments there are; null when they go on until the loan is paid off.
    /// </summary>
    /// <remarks>
    /// Together with a payment, some of the loan may be left after the last one, as at the end of a fixed interest period.
    /// </remarks>
    public int? NumberOfPayments { get; init; }

    /// <summary>
    /// The payment of a loan with equal payments; null when it follows from their number.
    /// </summary>
    public EDecimal? Payment { get; init; }

    /// <summary>
    /// How many decimal places every amount is rounded to, e.g., 2 for cents; null when nothing is rounded.
    /// </summary>
    public int? Decimals { get; init; }

    /// <summary>
    /// What is repaid in addition, by the number of the payment together with which it is due. It shortens the term, and the payments stay the same.
    /// </summary>
    public IReadOnlyDictionary<int, EDecimal> ExtraPayments { get; init; } = new Dictionary<int, EDecimal>();
}