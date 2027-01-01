using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Reads the arguments of amortization_schedule, and refuses a loan whose terms do not fit together before anything is computed.
/// </summary>
internal static class AmortizationArguments
{
    public const string LOAN_AMOUNT = "loan_amount";
    public const string ANNUAL_RATE = "annual_rate";
    public const string PERIODS_PER_YEAR = "periods_per_year";
    public const string REPAYMENT = "repayment";
    public const string PAYMENT_TIMING = "payment_timing";
    public const string EXTRA_PAYMENT_PERIODS = "extra_payment_periods";
    public const string EXTRA_PAYMENT_AMOUNTS = "extra_payment_amounts";
    public const string NUMBER_OF_PAYMENTS = "number_of_payments";
    public const string PAYMENT = "payment";
    public const string INITIAL_REPAYMENT_RATE = "initial_repayment_rate";
    public const string FIRST_PAYMENT_DATE = "first_payment_date";

    private static readonly Dictionary<string, RepaymentKind> REPAYMENTS = Enum.GetValues<RepaymentKind>().ToDictionary(kind => kind.Name, StringComparer.Ordinal);

    /// <summary>
    /// The ways to repay a loan, as the model names them.
    /// </summary>
    public static readonly string[] REPAYMENT_NAMES = [..REPAYMENTS.Keys];

    /// <summary>
    /// Reads the arguments.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The loan.</returns>
    /// <exception cref="ArgumentException">An argument is missing, or the arguments do not fit each other.</exception>
    public static AmortizationRequest Read(JsonElement arguments)
    {
        var loanAmount = NumberArgumentReader.ReadRequiredAmount(arguments, LOAN_AMOUNT);
        var annualRate = RateArguments.ReadRequired(arguments, ANNUAL_RATE);
        var periodsPerYear = ToolArgumentReader.ReadRequiredInt(arguments, PERIODS_PER_YEAR, 1, FinancialArguments.MAX_PERIODS_PER_YEAR);
        var repaymentName = ToolArgumentReader.ReadRequiredChoice(arguments, REPAYMENT, REPAYMENT_NAMES);
        var repayment = REPAYMENTS[repaymentName];
        var timing = FinancialArguments.TIMINGS[ToolArgumentReader.ReadRequiredChoice(arguments, PAYMENT_TIMING, FinancialArguments.TIMING_NAMES)];
        var amounts = ScheduleAmounts.Read(arguments);
        CheckIsPositive(LOAN_AMOUNT, loanAmount);
        amounts.Check(LOAN_AMOUNT, loanAmount);

        var hasEqualPayments = repayment is RepaymentKind.EQUAL_PAYMENTS;
        var numberOfPayments = ToolArgumentReader.ReadOptionalInt(arguments, NUMBER_OF_PAYMENTS, 1, MathLimits.MAX_PAYMENTS, "when the payments go on until the loan is paid off");
        var payment = NumberArgumentReader.ReadOptionalAmount(arguments, PAYMENT, "when it follows from the number of payments");
        var initialRepaymentRate = RateArguments.ReadOptional(arguments, INITIAL_REPAYMENT_RATE, "when nobody named an initial repayment");
        var given = new OperationArguments(repaymentName, REPAYMENT);
        given.RefuseUnused(PAYMENT, payment, hasEqualPayments);
        given.RefuseUnused(INITIAL_REPAYMENT_RATE, initialRepaymentRate, hasEqualPayments);
        given.Require(NUMBER_OF_PAYMENTS, numberOfPayments, !hasEqualPayments, "it says how many payments repay the loan");
        if (payment is not null && initialRepaymentRate is not null)
            throw new ArgumentException($"Both '{PAYMENT}' and '{INITIAL_REPAYMENT_RATE}' were given, but the payment follows from the initial repayment. Only one of them can be used.");

        if (numberOfPayments is null && payment is null && initialRepaymentRate is null)
            throw new ArgumentException($"The loan has neither '{NUMBER_OF_PAYMENTS}' nor '{PAYMENT}' nor '{INITIAL_REPAYMENT_RATE}', so nothing says how it is paid off. At least one of them is required for the {REPAYMENT} '{repaymentName}'.");

        if (payment is not null)
            CheckIsPositive(PAYMENT, payment);

        // The interest of a period is known at its end only, and nothing else is due before the loan is paid back:
        if (repayment is RepaymentKind.INTEREST_ONLY && timing is PaymentTiming.BEGINNING_OF_PERIOD)
            throw new ArgumentException($"The {REPAYMENT} '{repaymentName}' goes only with the {PAYMENT_TIMING} '{PaymentTiming.END_OF_PERIOD.Name}', since the payments are the interest of the period before them.");

        amounts.Check(PAYMENT, payment);
        return new(loanAmount, annualRate, periodsPerYear, repayment, timing, amounts)
        {
            NumberOfPayments = numberOfPayments,
            Payment = payment,
            InitialRepaymentRate = initialRepaymentRate,
            FirstPaymentDate = ReadFirstPaymentDate(arguments, periodsPerYear),
            ExtraPayments = ReadExtraPayments(arguments, amounts, numberOfPayments),
        };
    }

    private static DateOnly? ReadFirstPaymentDate(JsonElement arguments, int periodsPerYear)
    {
        var date = ToolArgumentReader.ReadOptionalDate(arguments, FIRST_PAYMENT_DATE, "when nobody named it");
        return date is null || PaymentRhythm.TryOf(periodsPerYear, out _)
            ? date
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"With '{FIRST_PAYMENT_DATE}', argument '{PERIODS_PER_YEAR}' has to be {FinancialArguments.KNOWN_PERIODS_PER_YEAR}, but was {periodsPerYear}. Any other number leaves open when the payments after the first one are due."));
    }

    private static Dictionary<int, EDecimal> ReadExtraPayments(JsonElement arguments, ScheduleAmounts amounts, int? numberOfPayments)
    {
        // The schema asks for both lists in any case, and an empty one says the same as none:
        const string WHEN_LEFT_OUT = "when there are no extra payments";
        var numbers = NumberArgumentReader.ReadOptionalCounts(arguments, EXTRA_PAYMENT_PERIODS, numberOfPayments ?? MathLimits.MAX_PAYMENTS, WHEN_LEFT_OUT) ?? [];
        IReadOnlyList<EDecimal> values = ToolArgumentReader.TryGetArgument(arguments, EXTRA_PAYMENT_AMOUNTS, out _) ? NumberArgumentReader.ReadRequiredAmounts(arguments, EXTRA_PAYMENT_AMOUNTS) : [];
        if (numbers.Count != values.Count)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{EXTRA_PAYMENT_PERIODS}' has {numbers.Count} values and argument '{EXTRA_PAYMENT_AMOUNTS}' has {values.Count}, but every extra payment has one value in each of them."));

        var extraPayments = new Dictionary<int, EDecimal>();
        foreach (var (number, value) in numbers.Zip(values))
        {
            if (value.Sign <= 0)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Every value of argument '{EXTRA_PAYMENT_AMOUNTS}' has to be above 0, but the one for payment {number} was {amounts.Write(value)}."));

            amounts.Check(EXTRA_PAYMENT_AMOUNTS, value);
            if (!extraPayments.TryAdd(number, value))
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{EXTRA_PAYMENT_PERIODS}' names the payment {number} twice, but each payment has at most one extra payment."));
        }

        return extraPayments;
    }

    private static void CheckIsPositive(string argument, EDecimal amount)
    {
        if (amount.Sign <= 0)
            throw new ArgumentException($"Argument '{argument}' has to be above 0. The loan and its payments are both written as positive amounts.");
    }
}
