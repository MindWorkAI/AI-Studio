using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Computes the repayment schedule of a loan, and words it for the model and for the user.
/// </summary>
/// <param name="request">The loan.</param>
/// <param name="token">The cancellation token of the computation.</param>
internal sealed class AmortizationComputation(AmortizationRequest request, CancellationToken token)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AmortizationComputation).Namespace, nameof(AmortizationComputation));

    /// <summary>
    /// The most years whose sums the model reads. Hardly any loan takes longer.
    /// </summary>
    private const int MAX_YEARS_SHOWN = 40;

    private const int DIGITS_OF_RATE = 15;

    /// <summary>
    /// How many digits a payment has which follows from the initial repayment, as many as the schedule keeps without rounding.
    /// </summary>
    private const int DIGITS_OF_PAYMENT = 60;

    private static readonly TableNumberFormat NUMBER_FORMAT = TableNumberFormat.TryRead("0", out var format) ? format : throw new InvalidOperationException("Plain numbers have no format.");

    private readonly ScheduleAmounts amounts = request.Amounts;

    /// <summary>
    /// Computes the schedule and checks it.
    /// </summary>
    /// <returns>The answer, whose table is not stored yet.</returns>
    /// <exception cref="MathComputationException">The payments do not pay the loan off, or a rate cannot be read.</exception>
    public ScheduleAnswer Compute()
    {
        var annualRate = RateArguments.Evaluate(request.AnnualRate, AmortizationArguments.ANNUAL_RATE, token);
        var initialRepaymentRate = request.InitialRepaymentRate is { } text ? RateArguments.Evaluate(text, AmortizationArguments.INITIAL_REPAYMENT_RATE, token) : null;
        var plan = new RepaymentSchedule(new(request.LoanAmount, annualRate, request.PeriodsPerYear, request.Repayment, request.Timing)
        {
            NumberOfPayments = request.NumberOfPayments,
            Payment = initialRepaymentRate is null ? request.Payment : this.PaymentFrom(annualRate, initialRepaymentRate),
            Decimals = this.amounts.Decimals,
            ExtraPayments = request.ExtraPayments,
        }, token).Compute();

        var verification = RepaymentPlanCheck.Confirms(plan, token) ? SymbolicVerification.PASSED : SymbolicVerification.FAILED;
        return new(this.Summarize(plan, initialRepaymentRate), this.CreateTable(plan), verification, [..this.FindIssues(plan)]);
    }

    private EDecimal PaymentFrom(EDecimal annualRate, EDecimal initialRepaymentRate)
    {
        var values = new FormulaValues()
            .Set(LoanFormulas.LOAN, Entity.Number.Real.Create(request.LoanAmount))
            .Set(InterestFormulas.NOMINAL_RATE, Entity.Number.Real.Create(annualRate))
            .Set(LoanFormulas.INITIAL_REPAYMENT, Entity.Number.Real.Create(initialRepaymentRate))
            .Set(LoanFormulas.PAYMENTS_PER_YEAR, request.PeriodsPerYear);

        var payment = NumericEvaluator.EvaluateAt(FormulaExpression.Read(LoanFormulas.PAYMENT_FROM_INITIAL_REPAYMENT).With(values).Right, DIGITS_OF_PAYMENT).RealPart.EDecimal;
        return this.amounts.Decimals is { } decimals ? payment.Quantize(-decimals, ERounding.HalfUp) : payment;
    }

    private JsonObject Summarize(RepaymentPlan plan, EDecimal? initialRepaymentRate)
    {
        var summary = new JsonObject
        {
            ["loan_amount"] = this.Write(request.LoanAmount),
            ["annual_rate"] = MathFormatting.FormatDecimal(plan.Terms.AnnualRate, DIGITS_OF_RATE),
            ["periods_per_year"] = request.PeriodsPerYear,
            ["repayment"] = request.Repayment.Name,
            ["payment_timing"] = request.Timing.Name,
            ["rounding"] = this.amounts.RoundingName,
        };

        if (this.amounts.Money.Currency is { } currency)
            summary["currency"] = currency;

        if (initialRepaymentRate is not null)
            summary["initial_repayment_rate"] = MathFormatting.FormatDecimal(initialRepaymentRate, DIGITS_OF_RATE);

        summary["number_of_payments"] = plan.Periods.Count;
        if (plan.RegularPayment is { } payment)
            summary["payment"] = this.Write(payment);

        summary["last_payment"] = this.Write(plan.LastPeriod.Payment);
        if (request.DateOf(plan.LastPeriod.Number) is { } date)
            summary["last_payment_date"] = FinancialAnswer.Write(date);

        summary["total_interest"] = this.Write(plan.TotalInterest);
        if (request.ExtraPayments.Count > 0)
            summary["total_extra_payments"] = this.Write(plan.TotalExtraPayments);

        summary["total_paid"] = this.Write(plan.TotalPaid);
        summary["remaining_balance"] = this.Write(plan.LastPeriod.ClosingBalance);
        if (request.PeriodsPerYear > 1)
            summary["years"] = this.WriteYears(plan);

        if (this.FindFormula() is { } formula)
            summary["formula"] = FormulaWriter.WriteReference(formula);

        summary["assumptions"] = FinancialAnswer.Write(this.FindAssumptions(plan));
        return summary;
    }

    /// <summary>
    /// The formula of the payment, when the tool computed it.
    /// </summary>
    private Formula? FindFormula()
    {
        if (request.InitialRepaymentRate is not null)
            return LoanFormulas.PAYMENT_FROM_INITIAL_REPAYMENT;

        return request is { Repayment: RepaymentKind.EQUAL_PAYMENTS, Payment: null } ? RepaymentSchedule.FormulaOf(request.Timing) : null;
    }

    private JsonObject WriteYears(RepaymentPlan plan)
    {
        var hasDates = request.FirstPaymentDate is not null;
        List<KeyValuePair<string, Func<RepaymentYear, string>>> columns =
        [
            new(hasDates ? "calendar_year" : "year_of_loan", year => year.Year.ToString(CultureInfo.InvariantCulture)),
            new("payments", year => this.Write(year.Payments)),
            new("interest", year => this.Write(year.Interest)),
            new("principal", year => this.Write(year.Principal)),
            new("closing_balance", year => this.Write(year.ClosingBalance)),
        ];

        if (request.ExtraPayments.Count > 0)
            columns.Insert(columns.Count - 1, new("extra_payments", year => this.Write(year.ExtraPayments)));

        return ScheduleTable.Write(columns.Select(column => column.Key), this.SumByYear(plan).Take(MAX_YEARS_SHOWN).Select(year => columns.Select(column => column.Value(year))));
    }

    private IReadOnlyList<RepaymentYear> SumByYear(RepaymentPlan plan) => plan.SumByYear(number => request.DateOf(number)?.Year ?? ((number - 1) / request.PeriodsPerYear) + 1);

    private ScheduleTable CreateTable(RepaymentPlan plan)
    {
        List<ScheduleColumn<LoanPeriod<EDecimal>>> columns =
        [
            new("number", new(TB("No."), TableColumnType.NUMBER, NUMBER_FORMAT), period => period.Number.ToString(CultureInfo.InvariantCulture)),
            this.AmountColumn("opening_balance", TB("Opening balance"), period => period.OpeningBalance),
            this.AmountColumn("payment", TB("Payment"), period => period.Payment),
            this.AmountColumn("interest", TB("Interest"), period => period.Interest),
            this.AmountColumn("principal", TB("Principal"), period => period.Principal),
            this.AmountColumn("closing_balance", TB("Closing balance"), period => period.ClosingBalance),
        ];

        if (request.ExtraPayments.Count > 0)
            columns.Insert(columns.Count - 1, this.AmountColumn("extra_payment", TB("Extra payment"), period => period.ExtraPayment));

        if (request.FirstPaymentDate is not null)
            columns.Insert(1, new("due_date", new(TB("Due date"), TableColumnType.DATE), period => request.DateOf(period.Number) is { } date ? FinancialAnswer.Write(date) : string.Empty));

        return ScheduleTable.Of(ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID, request.Repayment.Name, columns, plan.Periods);
    }

    private ScheduleColumn<LoanPeriod<EDecimal>> AmountColumn(string key, string name, Func<LoanPeriod<EDecimal>, EDecimal> amountOf) =>
        new(key, new(name, TableColumnType.NUMBER, this.amounts.Money.ColumnFormat), period => this.Write(amountOf(period)));

    private IEnumerable<string> FindAssumptions(RepaymentPlan plan)
    {
        yield return request.PeriodsPerYear is 1
            ? "Every period bears the whole annual rate, which is a nominal one."
            : string.Create(CultureInfo.InvariantCulture, $"Every period bears 1/{request.PeriodsPerYear} of the annual rate, which is a nominal one, however many days it has.");

        if (request.Timing is PaymentTiming.BEGINNING_OF_PERIOD)
            yield return "Each payment is due at the beginning of its period, so the first one is due together with the loan and contains no interest.";
        else
            yield return "Each payment is due at the end of its period, so the first one is due one period after the loan was paid out.";

        yield return this.amounts.Assumption;
        if (request.Repayment is RepaymentKind.INTEREST_ONLY)
            yield return "The last payment repays the whole loan.";
        else if (this.amounts.IsRounded && plan.LastPeriod.ClosingBalance.IsZero)
            yield return "The last payment takes what is left, so it differs from the others.";

        if (request.ExtraPayments.Count > 0)
            yield return "Each extra payment is due together with the payment of the same number. It shortens the term, and the payments stay the same.";
    }

    private IEnumerable<string> FindIssues(RepaymentPlan plan)
    {
        var last = plan.LastPeriod;
        if (request.NumberOfPayments is { } number && plan.Periods.Count < number)
            yield return string.Create(CultureInfo.InvariantCulture, $"The loan is paid off with payment {last.Number}, before all {number} payments are due.");

        if (!last.ClosingBalance.IsZero)
            yield return string.Create(CultureInfo.InvariantCulture, $"The {plan.Periods.Count} payments do not pay the loan off: {this.Write(last.ClosingBalance)} is still owed after the last one{(request.Timing is PaymentTiming.BEGINNING_OF_PERIOD ? ", without the interest of the period which begins with it" : string.Empty)}.");

        foreach (var (extraNumber, amount) in request.ExtraPayments.OrderBy(pair => pair.Key))
        {
            var used = extraNumber <= plan.Periods.Count ? plan.Periods[extraNumber - 1].ExtraPayment : EDecimal.Zero;
            if (used.CompareTo(amount) < 0)
                yield return string.Create(CultureInfo.InvariantCulture, $"Of the extra payment of {this.Write(amount)} with payment {extraNumber}, {(used.IsZero ? "nothing" : $"only {this.Write(used)}")} is needed to pay the loan off.");
        }

        if (request.PeriodsPerYear > 1 && this.SumByYear(plan).Count is var years and > MAX_YEARS_SHOWN)
            yield return string.Create(CultureInfo.InvariantCulture, $"'years' has only the first {MAX_YEARS_SHOWN} of {years} years.");
    }

    private string Write(EDecimal amount) => this.amounts.Write(amount);
}
