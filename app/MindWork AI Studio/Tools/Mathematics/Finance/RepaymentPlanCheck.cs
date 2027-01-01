using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Checks a repayment schedule in another way than it was computed: at the rate of the loan, its payments are worth the loan.
/// </summary>
public static class RepaymentPlanCheck
{
    /// <summary>
    /// How many digits the rate per period has.
    /// </summary>
    private const int DIGITS_OF_RATE = 60;

    /// <summary>
    /// By which part of the loan both sides may differ, which covers the digits of every step.
    /// </summary>
    private static readonly EDecimal TOLERANCE = EDecimal.FromString("1E-30");

    private static readonly EDecimal HALF = EDecimal.FromString("0.5");

    /// <summary>
    /// Whether the schedule is right.
    /// </summary>
    /// <remarks>
    /// Each rounded interest is off by half a cent at most, which is worth less the later it is due. So the value of all payments
    /// and of the remaining balance may differ from the loan by the value of these half cents, and by nothing else.
    /// </remarks>
    /// <param name="plan">The schedule.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    public static bool Confirms(RepaymentPlan plan, CancellationToken token)
    {
        var terms = plan.Terms;
        var rate = terms.AnnualRate.Divide(EDecimal.FromInt32(terms.PeriodsPerYear), PrecisionContexts.Of(DIGITS_OF_RATE));
        var tolerance = terms.Amount.Multiply(TOLERANCE);

        var payments = plan.Periods.Select(period => new CashFlow(period.Payment.Add(period.ExtraPayment), TimeOf(period))).Append(new(plan.LastPeriod.ClosingBalance, TimeOf(plan.LastPeriod))).ToList();
        var value = new PresentValue(payments, token).At(rate);
        var allowedDifference = tolerance.Add(value.Error);
        if (terms.Decimals is { } decimals)
        {
            var half = HALF.ScaleByPowerOfTen(-decimals);
            var roundings = new PresentValue([..plan.Periods.Select(period => new CashFlow(half, TimeOf(period)))], token).At(rate);
            allowedDifference = allowedDifference.Add(roundings.Value).Add(roundings.Error);
        }

        // Whatever is paid is either interest or repayment:
        var unexplained = plan.TotalPaid.Add(plan.LastPeriod.ClosingBalance).Subtract(terms.Amount).Subtract(plan.TotalInterest);
        return value.Value.Subtract(terms.Amount).Abs().CompareTo(allowedDifference) <= 0 && unexplained.Abs().CompareTo(tolerance) <= 0;

        ERational TimeOf(LoanPeriod<EDecimal> period) => ERational.FromInt32(terms.Timing is PaymentTiming.BEGINNING_OF_PERIOD ? period.Number - 1 : period.Number);
    }
}