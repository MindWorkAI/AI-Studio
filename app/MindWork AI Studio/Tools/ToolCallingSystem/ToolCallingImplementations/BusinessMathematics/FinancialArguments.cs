using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Reads the arguments of financial_mathematics, and refuses payments which do not fit together before anything is computed.
/// </summary>
/// <remarks>
/// Everything which changes the result has to be named, such as the way to count days. Nothing is assumed in silence, since a
/// model would not know that there was a choice.
/// </remarks>
internal static class FinancialArguments
{
    public const string OPERATION = "operation";
    public const string CASH_FLOWS = "cash_flows";
    public const string REPETITIONS = "repetitions";
    public const string DATES = "dates";
    public const string DAY_COUNT = "day_count";
    public const string PERIODS_PER_YEAR = "periods_per_year";
    public const string DISCOUNT_RATE = "discount_rate";
    public const string NUMBER_OF_PAYMENTS = "number_of_payments";
    public const string PAYMENT = "payment";
    public const string PRESENT_VALUE = "present_value";
    public const string FUTURE_VALUE = "future_value";
    public const string PAYMENT_TIMING = "payment_timing";

    private const string WITHOUT_EQUAL_PAYMENTS = "for any operation but interest_rate";

    /// <summary>
    /// The most periods of a year, which are its days.
    /// </summary>
    public const int MAX_PERIODS_PER_YEAR = 366;

    private static readonly Dictionary<string, FinancialOperation> OPERATIONS = new(StringComparer.Ordinal)
    {
        ["net_present_value"] = FinancialOperation.NET_PRESENT_VALUE,
        ["internal_rate_of_return"] = FinancialOperation.INTERNAL_RATE_OF_RETURN,
        ["interest_rate"] = FinancialOperation.INTEREST_RATE,
        ["annual_percentage_rate"] = FinancialOperation.ANNUAL_PERCENTAGE_RATE,
    };

    private static readonly Dictionary<string, DayCountConvention> DAY_COUNTS = Enum.GetValues<DayCountConvention>().ToDictionary(convention => convention.Name, StringComparer.Ordinal);

    /// <summary>
    /// The times at which payments are due, by the names the model uses.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, PaymentTiming> TIMINGS = Enum.GetValues<PaymentTiming>().ToDictionary(timing => timing.Name, StringComparer.Ordinal);

    /// <summary>
    /// The operations, as the model names them.
    /// </summary>
    public static readonly string[] OPERATION_NAMES = [..OPERATIONS.Keys];

    /// <summary>
    /// The ways to count days, as the model names them.
    /// </summary>
    public static readonly string[] DAY_COUNT_NAMES = [..DAY_COUNTS.Keys];

    /// <summary>
    /// The times at which payments are due, as the model names them.
    /// </summary>
    public static readonly string[] TIMING_NAMES = [..TIMINGS.Keys];

    /// <summary>
    /// The numbers of payments per year which have dates of their own, for the texts of the model.
    /// </summary>
    public static readonly string KNOWN_PERIODS_PER_YEAR = $"{string.Join(", ", PaymentRhythm.KnownPeriodsPerYear.SkipLast(1))}, or {PaymentRhythm.KnownPeriodsPerYear[^1]}";

    /// <summary>
    /// The name of an operation, as the model uses it.
    /// </summary>
    /// <param name="operation">The operation.</param>
    public static string NameOf(FinancialOperation operation) => OPERATIONS.First(pair => pair.Value == operation).Key;

    /// <summary>
    /// Reads the arguments.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The computation.</returns>
    /// <exception cref="ArgumentException">The arguments do not fit the operation or each other.</exception>
    public static FinancialRequest Read(JsonElement arguments)
    {
        var operationName = ToolArgumentReader.ReadRequiredChoice(arguments, OPERATION, OPERATION_NAMES);
        var operation = OPERATIONS[operationName];
        var given = new OperationArguments(operationName);
        var usesEqualPayments = operation is FinancialOperation.INTEREST_RATE;
        var isConsumerCredit = operation is FinancialOperation.ANNUAL_PERCENTAGE_RATE;

        // The schema asks for a list in any case, and an empty one says the same as none:
        IReadOnlyList<EDecimal> amounts = usesEqualPayments && !ToolArgumentReader.TryGetArgument(arguments, CASH_FLOWS, out _) ? [] : NumberArgumentReader.ReadRequiredAmounts(arguments, CASH_FLOWS);
        var repetitions = NumberArgumentReader.ReadOptionalCounts(arguments, REPETITIONS, MathLimits.MAX_PAYMENTS, "when no amount repeats") is { Count: > 0 } counts ? counts : null;
        var dates = ToolArgumentReader.ReadOptionalDates(arguments, DATES, "for cash flows one period apart") is { Count: > 0 } days ? days : null;
        var dayCount = ToolArgumentReader.ReadOptionalChoice(arguments, DAY_COUNT, DAY_COUNT_NAMES, $"for cash flows without '{DATES}'");
        var periodsPerYear = ToolArgumentReader.ReadOptionalInt(arguments, PERIODS_PER_YEAR, 1, MAX_PERIODS_PER_YEAR, "when the result is to say nothing per year");
        var discountRate = RateArguments.ReadOptional(arguments, DISCOUNT_RATE, "for any operation but net_present_value");

        given.RefuseUnused(CASH_FLOWS, amounts.Count > 0 ? amounts : null, !usesEqualPayments);
        given.RefuseUnused(REPETITIONS, repetitions, !usesEqualPayments);
        given.RefuseUnused(DATES, dates, !usesEqualPayments);
        given.RefuseUnused(DAY_COUNT, dayCount, !usesEqualPayments && !isConsumerCredit);
        given.RefuseUnused(DISCOUNT_RATE, discountRate, operation is FinancialOperation.NET_PRESENT_VALUE);
        given.Require(DISCOUNT_RATE, discountRate, operation is FinancialOperation.NET_PRESENT_VALUE, "it names the rate per period, or per year with dates, at which the cash flows are discounted");
        given.Require(PERIODS_PER_YEAR, periodsPerYear, isConsumerCredit, "it says how often payments are due, e.g., 12 for every month, which decides whether whole years, months, or weeks are counted");

        if (ReadEqualPayments(arguments, operationName, usesEqualPayments) is { } equalPayments)
            return new(operation, equalPayments.ToSeries())
            {
                EqualPayments = equalPayments,
                PeriodsPerYear = periodsPerYear,
            };

        CheckAmounts(operation, operationName, amounts);
        CheckLength(REPETITIONS, repetitions?.Count, amounts.Count);
        CheckLength(DATES, dates?.Count, amounts.Count);
        var groups = amounts.Select((amount, index) => new PaymentGroup(amount, repetitions?[index] ?? 1, dates?[index])).ToList();
        if (groups.Sum(group => group.Count) is var count and > MathLimits.MAX_PAYMENTS)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The arguments stand for {count} cash flows, each repetition counted, but the tool takes at most {MathLimits.MAX_PAYMENTS}."));

        if (dates is null)
            CheckPeriods(operation, dayCount, periodsPerYear);
        else if (dayCount is null && !isConsumerCredit)
            throw new ArgumentException($"Argument '{DAY_COUNT}' is required together with '{DATES}', since the result depends on it: it says how days become years, e.g., act/365 as the functions XNPV and XIRR of spreadsheet programs count.");
        else
            CheckOrder(groups);

        return new(operation, new(groups, isConsumerCredit ? RhythmOfCredit(periodsPerYear) : dates is null ? null : RhythmOfDates(groups, periodsPerYear)))
        {
            DayCount = dayCount is null ? null : DAY_COUNTS[dayCount],
            PeriodsPerYear = dates is null && !isConsumerCredit ? periodsPerYear : null,
            DiscountRate = discountRate,
        };
    }

    /// <summary>
    /// Reads the arguments for equal payments, and refuses them for any operation which takes a list.
    /// </summary>
    /// <returns>The payments, or null for an operation which takes a list.</returns>
    private static EqualPayments? ReadEqualPayments(JsonElement arguments, string operationName, bool areUsed)
    {
        var number = ToolArgumentReader.ReadOptionalInt(arguments, NUMBER_OF_PAYMENTS, 1, MathLimits.MAX_PAYMENTS, WITHOUT_EQUAL_PAYMENTS);
        var payment = NumberArgumentReader.ReadOptionalAmount(arguments, PAYMENT, WITHOUT_EQUAL_PAYMENTS);
        var presentValue = NumberArgumentReader.ReadOptionalAmount(arguments, PRESENT_VALUE, "when nothing is received or paid at the start");
        var futureValue = NumberArgumentReader.ReadOptionalAmount(arguments, FUTURE_VALUE, "when nothing is received or paid at the end");
        var timing = ToolArgumentReader.ReadOptionalChoice(arguments, PAYMENT_TIMING, TIMING_NAMES, WITHOUT_EQUAL_PAYMENTS);

        var given = new OperationArguments(operationName);
        given.RefuseUnused(NUMBER_OF_PAYMENTS, number, areUsed);
        given.RefuseUnused(PAYMENT, payment, areUsed);
        given.RefuseUnused(PRESENT_VALUE, presentValue, areUsed);
        given.RefuseUnused(FUTURE_VALUE, futureValue, areUsed);
        given.RefuseUnused(PAYMENT_TIMING, timing, areUsed);
        given.Require(NUMBER_OF_PAYMENTS, number, areUsed, "it says how many equal payments there are");
        given.Require(PAYMENT, payment, areUsed, "it names the amount of each payment, positive when it is received and negative when it is paid");
        given.Require(PAYMENT_TIMING, timing, areUsed, "it says whether each payment is due at the end of its period, as for nearly every loan, or at its beginning, and the rate depends on it");
        if (number is not { } count || payment is null || timing is null)
            return null;

        var payments = new EqualPayments(count, payment, presentValue ?? EDecimal.Zero, futureValue ?? EDecimal.Zero, TIMINGS[timing]);
        var signs = new[] { payments.Payment.Sign, payments.PresentValue.Sign, payments.FutureValue.Sign };
        return signs.Contains(1) && signs.Contains(-1)
            ? payments
            : throw new ArgumentException($"The arguments '{PAYMENT}', '{PRESENT_VALUE}', and '{FUTURE_VALUE}' have no {(signs.Contains(1) ? "negative" : "positive")} amount. Money received is positive and money paid negative, and an interest rate needs both, such as a {PRESENT_VALUE} of 8000 and a {PAYMENT} of -200 for a loan.");
    }

    private static void CheckAmounts(FinancialOperation operation, string operationName, IReadOnlyList<EDecimal> amounts)
    {
        if (amounts.Count is 0)
            throw new ArgumentException($"Argument '{CASH_FLOWS}' is empty, but the operation '{operationName}' needs the amounts.");

        if (operation is FinancialOperation.NET_PRESENT_VALUE)
            return;

        // Without both, no rate balances anything, and a model which forgot the signs has to hear why:
        var hasReceived = amounts.Any(amount => amount.Sign > 0);
        if (!hasReceived || amounts.All(amount => amount.Sign >= 0))
            throw new ArgumentException($"Argument '{CASH_FLOWS}' has no amount {(hasReceived ? "below" : "above")} 0. Money received is positive and money paid negative, and the operation '{operationName}' needs both, such as [-10000, 3000, 4200, 6800].");
    }

    private static void CheckLength(string argument, int? count, int expected)
    {
        if (count is not null && count != expected)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{argument}' has {count} values and argument '{CASH_FLOWS}' has {expected}, but every amount has one value in each of them."));
    }

    /// <summary>
    /// Checks the arguments of payments without dates.
    /// </summary>
    private static void CheckPeriods(FinancialOperation operation, string? dayCount, int? periodsPerYear)
    {
        if (dayCount is not null)
            throw new ArgumentException($"Argument '{DAY_COUNT}' is only used together with '{DATES}'. Leave it out for cash flows one period apart.");

        if (periodsPerYear is not null && operation is FinancialOperation.NET_PRESENT_VALUE)
            throw new ArgumentException($"Argument '{PERIODS_PER_YEAR}' is not used for a net present value without '{DATES}', since '{DISCOUNT_RATE}' counts per period: 6% per year are \"0.06/12\" per month as a nominal rate, and \"1.06^(1/12) - 1\" as an effective one. Leave it out.");
    }

    /// <summary>
    /// Checks that no payment lies before the first one, to whose date all are discounted.
    /// </summary>
    private static void CheckOrder(IReadOnlyList<PaymentGroup> groups)
    {
        var start = groups[0].Date;
        if (groups.FirstOrDefault(group => group.Date < start) is { } early)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{DATES}' has the date {early.Date:yyyy-MM-dd} before the first one, {start:yyyy-MM-dd}. The first cash flow is the earliest one; the others may stand in any order."));
    }

    /// <summary>
    /// How far apart the payments of a consumer credit lie.
    /// </summary>
    private static PaymentRhythm RhythmOfCredit(int? periodsPerYear) => periodsPerYear is { } number && PaymentRhythm.TryOf(number, out var rhythm)
        ? rhythm
        : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{PERIODS_PER_YEAR}' was {periodsPerYear}, but has to be {KNOWN_PERIODS_PER_YEAR} for an annual percentage rate, since the law counts whole years, months, or weeks."));

    /// <summary>
    /// How far apart the repeated payments with dates lie, or null when nothing repeats.
    /// </summary>
    private static PaymentRhythm? RhythmOfDates(IReadOnlyList<PaymentGroup> groups, int? periodsPerYear)
    {
        if (groups.All(group => group.Count is 1))
            return periodsPerYear is null ? null : throw new ArgumentException($"Argument '{PERIODS_PER_YEAR}' is only used together with '{DATES}' when an amount repeats, since a rate with dates always counts per year. Leave it out.");

        return periodsPerYear is { } number && PaymentRhythm.TryOf(number, out var rhythm)
            ? rhythm
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{PERIODS_PER_YEAR}' {(periodsPerYear is null ? "is required" : $"was {periodsPerYear}, but has to be {KNOWN_PERIODS_PER_YEAR}")} together with '{DATES}' when an amount repeats: it says how far apart the repeated cash flows lie, e.g., 12 for a month."));
    }
}