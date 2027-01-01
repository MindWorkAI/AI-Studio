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

    /// <summary>
    /// The most periods of a year, which are its days.
    /// </summary>
    private const int MAX_PERIODS_PER_YEAR = 366;

    private static readonly Dictionary<string, FinancialOperation> OPERATIONS = new(StringComparer.Ordinal)
    {
        ["net_present_value"] = FinancialOperation.NET_PRESENT_VALUE,
        ["internal_rate_of_return"] = FinancialOperation.INTERNAL_RATE_OF_RETURN,
    };

    private static readonly Dictionary<string, DayCountConvention> DAY_COUNTS = Enum.GetValues<DayCountConvention>().ToDictionary(convention => convention.Name, StringComparer.Ordinal);

    /// <summary>
    /// The operations, as the model names them.
    /// </summary>
    public static readonly string[] OPERATION_NAMES = [..OPERATIONS.Keys];

    /// <summary>
    /// The ways to count days, as the model names them.
    /// </summary>
    public static readonly string[] DAY_COUNT_NAMES = [..DAY_COUNTS.Keys];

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
        var amounts = NumberArgumentReader.ReadRequiredAmounts(arguments, CASH_FLOWS);
        var repetitions = NumberArgumentReader.ReadOptionalCounts(arguments, REPETITIONS, MathLimits.MAX_PAYMENTS, "when no amount repeats") is { Count: > 0 } counts ? counts : null;
        var dates = ToolArgumentReader.ReadOptionalDates(arguments, DATES, "for cash flows one period apart") is { Count: > 0 } days ? days : null;
        var dayCount = ToolArgumentReader.ReadOptionalChoice(arguments, DAY_COUNT, DAY_COUNT_NAMES, $"for cash flows without '{DATES}'");
        var periodsPerYear = ToolArgumentReader.ReadOptionalInt(arguments, PERIODS_PER_YEAR, 1, MAX_PERIODS_PER_YEAR, "when the result is to say nothing per year");
        var discountRate = RateArguments.ReadOptional(arguments, DISCOUNT_RATE, "for any operation but net_present_value");

        var given = new OperationArguments(operationName);
        given.RefuseUnused(DISCOUNT_RATE, discountRate, operation is FinancialOperation.NET_PRESENT_VALUE);
        given.Require(DISCOUNT_RATE, discountRate, operation is FinancialOperation.NET_PRESENT_VALUE, "it names the rate per period, or per year with dates, at which the cash flows are discounted");

        CheckAmounts(operation, operationName, amounts);
        CheckLength(REPETITIONS, repetitions?.Count, amounts.Count);
        CheckLength(DATES, dates?.Count, amounts.Count);
        var groups = amounts.Select((amount, index) => new PaymentGroup(amount, repetitions?[index] ?? 1, dates?[index])).ToList();
        if (groups.Sum(group => group.Count) is var count and > MathLimits.MAX_PAYMENTS)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The arguments stand for {count} cash flows, each repetition counted, but the tool takes at most {MathLimits.MAX_PAYMENTS}."));

        if (dates is null)
            CheckPeriods(operation, dayCount, periodsPerYear);
        else if (dayCount is null)
            throw new ArgumentException($"Argument '{DAY_COUNT}' is required together with '{DATES}', since the result depends on it: it says how days become years, e.g., act/365 as the functions XNPV and XIRR of spreadsheet programs count.");
        else
            CheckOrder(groups);

        return new(operation, new(groups, dates is null ? null : RhythmOf(groups, periodsPerYear)))
        {
            DayCount = dayCount is null ? null : DAY_COUNTS[dayCount],
            PeriodsPerYear = dates is null ? periodsPerYear : null,
            DiscountRate = discountRate,
        };
    }

    private static void CheckAmounts(FinancialOperation operation, string operationName, IReadOnlyList<EDecimal> amounts)
    {
        if (amounts.Count is 0)
            throw new ArgumentException($"Argument '{CASH_FLOWS}' is empty, but the operation '{operationName}' needs the amounts.");

        if (operation is not FinancialOperation.INTERNAL_RATE_OF_RETURN)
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
    /// How far apart the repeated payments with dates lie, or null when nothing repeats.
    /// </summary>
    private static PaymentRhythm? RhythmOf(IReadOnlyList<PaymentGroup> groups, int? periodsPerYear)
    {
        if (groups.All(group => group.Count is 1))
            return periodsPerYear is null ? null : throw new ArgumentException($"Argument '{PERIODS_PER_YEAR}' is only used together with '{DATES}' when an amount repeats, since a rate with dates always counts per year. Leave it out.");

        return periodsPerYear is { } number && PaymentRhythm.TryOf(number, out var rhythm)
            ? rhythm
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{PERIODS_PER_YEAR}' {(periodsPerYear is null ? "is required" : $"was {periodsPerYear}, but has to be {KNOWN_PERIODS_PER_YEAR}")} together with '{DATES}' when an amount repeats: it says how far apart the repeated cash flows lie, e.g., 12 for a month."));
    }
}