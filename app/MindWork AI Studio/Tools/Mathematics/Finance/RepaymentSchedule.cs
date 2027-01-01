using System.Globalization;

using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Computes the repayment schedule of a loan, payment by payment.
/// </summary>
/// <remarks>
/// Banks round the interest of every period to cents, so no formula leads to the exact balance, and the last payment takes
/// what is left. Without rounding, the balance is the one of the formula book, as a test proves with symbols.<br/><br/>
/// Use it inside a computation of MathComputationService.
/// </remarks>
/// <param name="terms">The terms of the loan.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class RepaymentSchedule(LoanTerms terms, CancellationToken token)
{
    /// <summary>
    /// How many digits an amount without rounding has at the end, more than any result returns.
    /// </summary>
    private const int DIGITS = 40;

    /// <summary>
    /// How many more digits the formula for the payment gets, since it subtracts numbers which differ only by the interest.
    /// </summary>
    private const int DIGITS_LOST_TO_LOW_RATES = 50;

    private const int SHOWN_DIGITS = 15;

    /// <summary>
    /// A rate below which the interest changes none of the digits.
    /// </summary>
    private static readonly EDecimal NEGLIGIBLE_RATE = EDecimal.FromString("1E-50");

    /// <summary>
    /// The part of the loan which counts as paid off when nothing is rounded.
    /// </summary>
    /// <remarks>
    /// A payment which somebody computed before has some 15 digits. The tiny rest it leaves would otherwise become a payment of its own.
    /// </remarks>
    private static readonly EDecimal NEGLIGIBLE_PART = EDecimal.FromString("1E-9");

    /// <summary>
    /// The precision of every step; null when the amounts are rounded, since every step is exact then.
    /// </summary>
    private readonly EContext? context = terms.Decimals is null ? PrecisionContexts.Of(CountDigits(terms)) : null;

    /// <summary>
    /// Computes the schedule.
    /// </summary>
    /// <returns>The schedule.</returns>
    /// <exception cref="MathComputationException">The payment does not repay the loan, or not within the number of payments the tool takes.</exception>
    public RepaymentPlan Compute()
    {
        var steps = new LoanPeriods<EDecimal>((left, right) => left.Add(right, this.context), (left, right) => left.Subtract(right, this.context));
        var regularPayment = terms.Repayment is RepaymentKind.EQUAL_PAYMENTS ? terms.Payment ?? this.ComputePayment() : null;
        var regularPrincipal = terms is { Repayment: RepaymentKind.EQUAL_PRINCIPAL, NumberOfPayments: { } number } ? this.Round(terms.Amount, number) : EDecimal.Zero;

        var periods = new List<LoanPeriod<EDecimal>>();
        var balance = terms.Amount;
        do
        {
            token.ThrowIfCancellationRequested();
            if (periods.Count == MathLimits.MAX_PAYMENTS)
                throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The payment of {Show(regularPayment)} has not paid off the loan after {MathLimits.MAX_PAYMENTS} payments, and the tool computes no more."));

            var period = this.Next(steps, periods.Count + 1, balance, regularPayment, regularPrincipal);
            periods.Add(period);
            balance = period.ClosingBalance;
        }
        while (balance.Sign > 0 && periods.Count != terms.NumberOfPayments);

        return new(terms, regularPayment, periods);
    }

    private LoanPeriod<EDecimal> Next(LoanPeriods<EDecimal> steps, int number, EDecimal balance, EDecimal? regularPayment, EDecimal regularPrincipal)
    {
        // A loan with a payment of its own may leave a balance; any other one ends with its last payment:
        var endsTheLoan = number == terms.NumberOfPayments && terms.Payment is null;
        var interest = number is 1 && terms.Timing is PaymentTiming.BEGINNING_OF_PERIOD ? EDecimal.Zero : this.Round(balance.Multiply(terms.AnnualRate), terms.PeriodsPerYear);
        var principal = regularPayment is null ? regularPrincipal : regularPayment.Subtract(interest, this.context);
        if (endsTheLoan || this.IsPaidOffWith(principal, balance))
            return steps.WithPrincipal(number, balance, interest, balance, EDecimal.Zero);

        if (regularPayment is not null)
            this.CheckRepayment(number, regularPayment, interest);

        var rest = balance.Subtract(principal, this.context);
        var extraPayment = terms.ExtraPayments.TryGetValue(number, out var amount) ? EDecimal.Min(amount, rest) : EDecimal.Zero;
        return regularPayment is null
            ? steps.WithPrincipal(number, balance, interest, principal, extraPayment)
            : steps.WithPayment(number, balance, interest, regularPayment, extraPayment);
    }

    private bool IsPaidOffWith(EDecimal principal, EDecimal balance)
    {
        var rest = balance.Subtract(principal, this.context);
        return rest.Sign <= 0 || (terms.Decimals is null && rest.CompareTo(terms.Amount.Multiply(NEGLIGIBLE_PART)) < 0);
    }

    /// <summary>
    /// Refuses a payment which the interest uses up. The balance would stay the same or grow.
    /// </summary>
    private void CheckRepayment(int number, EDecimal payment, EDecimal interest)
    {
        var comparison = payment.CompareTo(interest);
        if (comparison > 0 || (comparison is 0 && terms is { Payment: not null, NumberOfPayments: not null }))
            return;

        var rounded = terms is { Payment: null, Decimals: { } decimals } ? string.Create(CultureInfo.InvariantCulture, $", rounded to {decimals} decimal places,") : string.Empty;
        throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The payment of {Show(payment)}{rounded} is not higher than the interest of {Show(interest)} due with payment {number}, so it never pays the loan off."));
    }

    /// <summary>
    /// The payment which pays the loan off with the last one, from the formula book.
    /// </summary>
    private EDecimal ComputePayment()
    {
        var number = terms.NumberOfPayments ?? throw new InvalidOperationException("A loan with equal payments needs their number or their amount.");
        if (terms.AnnualRate.Abs().CompareTo(NEGLIGIBLE_RATE) < 0)
            return this.Round(terms.Amount, number);

        var values = new FormulaValues()
            .Set(LoanFormulas.LOAN, Entity.Number.Real.Create(terms.Amount))
            .Set(FinancialVariables.RATE, Entity.Number.Real.Create(terms.AnnualRate) / terms.PeriodsPerYear)
            .Set(FinancialVariables.PAYMENTS, number);

        var formula = FormulaExpression.Read(FormulaOf(terms.Timing)).With(values).Right;
        return this.Round(NumericEvaluator.EvaluateAt(formula, CountDigits(terms) + DIGITS_LOST_TO_LOW_RATES).RealPart.EDecimal, 1);
    }

    /// <summary>
    /// The formula for the payment.
    /// </summary>
    /// <param name="timing">When each payment is due.</param>
    public static Formula FormulaOf(PaymentTiming timing) => timing is PaymentTiming.BEGINNING_OF_PERIOD ? LoanFormulas.PAYMENT_DUE : LoanFormulas.PAYMENT;

    /// <summary>
    /// Divides an amount and rounds it once, when the terms say so to their decimal places, where 5 is rounded up.
    /// </summary>
    private EDecimal Round(EDecimal amount, int divisor) => terms.Decimals is { } decimals
        ? amount.DivideToExponent(EDecimal.FromInt32(divisor), -decimals, ERounding.HalfUp)
        : amount.Divide(EDecimal.FromInt32(divisor), this.context);

    /// <summary>
    /// How many digits to compute with. Every rounding bears interest as the balance does, so it needs as many more as the loan would grow by without payments.
    /// </summary>
    private static int CountDigits(LoanTerms terms) => DIGITS + (int)Math.Ceiling((terms.NumberOfPayments ?? MathLimits.MAX_PAYMENTS) * Math.Log10(1 + Math.Max(0, terms.AnnualRate.ToDouble()) / terms.PeriodsPerYear));

    private static string Show(EDecimal? amount) => MathFormatting.FormatDecimal(amount ?? EDecimal.Zero, SHOWN_DIGITS);
}
