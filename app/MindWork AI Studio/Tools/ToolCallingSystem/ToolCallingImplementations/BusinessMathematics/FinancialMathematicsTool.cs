using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.PluginSystem;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Judges cash flows, such as those of an investment or a loan, by their net present value and their interest rates.
/// </summary>
/// <remarks>
/// Models guess rates, or try a few values and stop close to one. They also fill gaps in silence: whether the first payment is
/// discounted, or how days become years. So this tool computes locally, asks for every convention which changes the result,
/// and states them in its answer. It finds all rates of return, where spreadsheet programs show the one closest to a
/// guess, see InterestRateSearch.<br/><br/>
/// Its result holds nothing but numbers, and sentences of its own, so it needs no prompt injection filter, and nothing leaves
/// AI Studio. The tool belongs to the Business Mathematics collection, see BusinessMathematicsToolCollection.
/// </remarks>
public sealed class FinancialMathematicsTool(MathComputationService computationService) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FinancialMathematicsTool).Namespace, nameof(FinancialMathematicsTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FinancialMathematicsTool).Namespace, nameof(FinancialMathematicsTool));

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `financial_mathematics` for the net present value and the internal rate of return of cash flows, such as those of an investment or a loan, with or without dates, for the interest rate of equal payments, and for the annual percentage rate of a credit. Never estimate a rate, and never try values yourself to find one.";

    /// <summary>
    /// How many different amounts the user reads who confirms the call. Hundreds of them would hide what the call does.
    /// </summary>
    private const int MAX_SHOWN_AMOUNTS = 12;

    public string ImplementationKey => ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID,
        ImplementationKey = ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Business Mathematics collection states it, see BusinessMathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}}
                                   - `{{FinancialArguments.CASH_FLOWS}}` are positive for money received and negative for money paid, all seen by the same person: an investor pays first, `[-10000, 3000, 4200, 6800]`, and a borrower receives first, `[200000, -1432.86]`.
                                   - For a loan, a lease, or a savings plan with equal payments, `interest_rate` finds the rate from the number of payments and the amounts. `{{FinancialArguments.PAYMENT_TIMING}}` changes it: ask the user when it is not clear, except for a loan, whose payments are due at the end of each period.
                                   - `annual_percentage_rate` is the effective annual rate of a credit by the law of the European Union, in Germany the "effektiver Jahreszins" of the PAngV. `{{FinancialArguments.CASH_FLOWS}}` hold what the borrower receives and every cost the law counts: a fee at the start lowers the first amount. Ask which costs there are when the user names none, and give `annual_percentage_rate_percent`.
                                   - Write equal amounts in a row once, with their number in `{{FinancialArguments.REPETITIONS}}`: `[1, 240]` for the loan above with 240 payments. Check `number_of_cash_flows` and `sum_of_cash_flows` in the result.
                                   - A rate is a fraction: 5% is `0.05`. Without dates, it counts per period, so the rate of monthly cash flows is a monthly one. When the user names a rate per year for them, find out whether it is a nominal or an effective one.
                                   - With `{{FinancialArguments.DATES}}`, rates count per year, and `{{FinancialArguments.DAY_COUNT}}` changes the result. Unless the user or a contract names another convention, take `{{DayCountConvention.ACT_365.Name}}`, as spreadsheet programs do, and say so.
                                   - `rates` lists every rate above -100% which solves the task, not only one. Give all of them. An empty list with `complete` means that there is none: say so, and never offer an estimate instead. When `complete` is `false`, `issues` says what is missing.
                                   - `rate` is a fraction and `rate_percent` the same in percent. `nominal_annual_rate_percent` is the rate per period times the periods per year, and `effective_annual_rate_percent` includes compound interest. Say which one you give.
                                   - Mention the `assumptions` in your answer, and what `issues` says.
                                   - Round amounts of money to cents and rates to two decimal places of a percent, unless the user asks for more, and never give more than `digits`.
                                   - `verification` says how the result was checked: `proved`, `passed`, when it was only checked numerically, `failed`, or `not_possible`. Never present a result with `failed` as correct, and say when the check was `not_possible`.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID,
            DescriptionForLLM = "Judge the cash flows of an investment or a loan locally: their net present value (NPV) at a discount rate, every internal rate of return (IRR), the interest rate (RATE) behind equal installments, and the annual percentage rate (APR, effektiver Jahreszins) of a credit in the European Union, with each rate per year as well. The cash flows lie one period apart or have any dates, as in the functions XNPV and XIRR of spreadsheet programs. Each result states its conventions and is checked.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredEnum(FinancialArguments.OPERATION, $"What to do. net_present_value discounts the cash flows at discount_rate and adds them up. internal_rate_of_return finds every rate at which that sum is 0. annual_percentage_rate does so with the times which the law of the European Union demands for a credit. interest_rate does so for equal payments, which {FinancialArguments.NUMBER_OF_PAYMENTS} and {FinancialArguments.PAYMENT} describe instead of {FinancialArguments.CASH_FLOWS}.", FinancialArguments.OPERATION_NAMES)
                .RequiredNumberArray(FinancialArguments.CASH_FLOWS, $"The amounts, positive for money received and negative for money paid, e.g., [-10000, 3000, 4200, 6800] for an investment. The first one is due at the start, and without dates, each further one is due one period later; 0 stands for a period without a cash flow. An amount which occurs several times in a row stands here once, see {FinancialArguments.REPETITIONS}. An empty list for interest_rate. At most {MathLimits.MAX_PAYMENTS} cash flows, each repetition counted.")
                .OptionalIntegerArray(FinancialArguments.REPETITIONS, $"How often each amount occurs in a row, with one whole number for each amount of {FinancialArguments.CASH_FLOWS}, e.g., [1, 240] for the cash_flows [200000, -1432.86] of a loan with 240 payments. Leave it out when no amount repeats.")
                .OptionalStringArray(FinancialArguments.DATES, $"The date of each amount of {FinancialArguments.CASH_FLOWS}, e.g., [\"2027-01-31\", \"2027-07-15\"], and for a repeated amount the date of its first payment. The first date is the earliest one. Leave it out for cash flows one period apart.")
                .OptionalEnum(FinancialArguments.DAY_COUNT, $"Only with {FinancialArguments.DATES}, and required there except for annual_percentage_rate, whose law counts in its own way: how days become years. act/365 divides them by 365, as the functions XNPV and XIRR of spreadsheet programs do, and act/360 by 360, as on the money market. act/act divides the days of a leap year by 366 and all others by 365. 30E/360 counts 30 days for every month and 360 for every year.", FinancialArguments.DAY_COUNT_NAMES)
                .OptionalInteger(FinancialArguments.PERIODS_PER_YEAR, $"How many periods a year has, e.g., 12 for monthly cash flows. Without {FinancialArguments.DATES}, only for internal_rate_of_return and interest_rate, which then give each rate per year as well. With {FinancialArguments.DATES}, only when an amount repeats, and required there: {FinancialArguments.KNOWN_PERIODS_PER_YEAR}. Always required for annual_percentage_rate, with one of these numbers.")
                .OptionalString(FinancialArguments.DISCOUNT_RATE, $"Only for net_present_value, and required there: the discount rate as a fraction, either a number, e.g., 0.05 for 5%, or a formula. It counts per period, or per year with {FinancialArguments.DATES}. For monthly cash flows, 6% per year are 0.06/12 as a nominal rate, and 1.06^(1/12) - 1 as an effective one.")
                .OptionalInteger(FinancialArguments.NUMBER_OF_PAYMENTS, $"Only for interest_rate, and required there: how many equal payments there are, e.g., 48 for four years of monthly payments. At most {MathLimits.MAX_PAYMENTS}.")
                .OptionalNumber(FinancialArguments.PAYMENT, "Only for interest_rate, and required there: the amount of each payment, positive when it is received and negative when it is paid, e.g., -200 for the payment of a loan.")
                .OptionalNumber(FinancialArguments.PRESENT_VALUE, "Only for interest_rate: what is received (positive) or paid (negative) at the start, e.g., 8000 for a loan of this amount. Leave it out for nothing.")
                .OptionalNumber(FinancialArguments.FUTURE_VALUE, "Only for interest_rate: what is received (positive) or paid (negative) at the end of the last period on top of the payments, e.g., 10000 for what a savings plan pays out, or -2000 for the final payment of a loan. Leave it out for nothing.")
                .OptionalEnum(FinancialArguments.PAYMENT_TIMING, "Only for interest_rate, and required there: when each payment is due. Nearly every loan is paid at the end of each period, and a rent or a lease at the beginning.", FinancialArguments.TIMING_NAMES)
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_FINANCIAL_MATHEMATICS;

    // Everything is computed locally:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Financial Mathematics");

    public string GetDescription() => TA("Lets the AI calculate the net present value and the internal rate of return of an investment or a loan, also when money flows on any dates, the interest rate behind equal installments, and the annual percentage rate of a credit in the European Union. When several rates exist, the AI gets all of them. Everything is computed and checked right on your computer.");

    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolCallDescription?>(new(Describe(FinancialArguments.Read(arguments), I18N.I.Culture)));

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = FinancialArguments.Read(arguments);
        return new() { JsonContent = await computationService.ComputeAsync(computationToken => Compute(request, computationToken), token) };
    }

    /// <summary>
    /// Computes the result for the model. Call it inside a computation of MathComputationService.
    /// </summary>
    /// <param name="request">The computation.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    internal static JsonObject Compute(FinancialRequest request, CancellationToken token) => request.Operation switch
    {
        FinancialOperation.NET_PRESENT_VALUE => new NetPresentValueComputation(request, token).Compute(),
        FinancialOperation.INTERNAL_RATE_OF_RETURN or FinancialOperation.INTEREST_RATE or FinancialOperation.ANNUAL_PERCENTAGE_RATE => new InterestRateComputation(request, token).Compute(),
        _ => throw new ArgumentOutOfRangeException(nameof(request), request.Operation, "Nobody implemented this operation."),
    };

    /// <summary>
    /// Says what the call is about to do, for the user who confirms it.
    /// </summary>
    private static List<ToolCallSentence> Describe(FinancialRequest request, CultureInfo culture)
    {
        List<ToolCallSentence> sentences = request.EqualPayments is { } payments ? DescribeEqualPayments(payments, culture) : DescribeList(request, culture);
        if (request.DayCount is { } convention)
            sentences.Add(new(TB("The AI wants to count the days between the payments by the convention '{0}'."), [ToolCallValue.Of(convention.Name)]));

        if (request.PeriodsPerYear is { } periods)
            sentences.Add(new(TB("The AI also wants the rate per year, which has {0} periods."), [ToolCallValue.Of(periods)]));

        return sentences;
    }

    private static List<ToolCallSentence> DescribeEqualPayments(EqualPayments payments, CultureInfo culture)
    {
        ToolCallValue[] values = [ToolCallValue.Of(payments.Count), ToolCallValue.Of(Show(payments.Payment, culture))];
        List<ToolCallSentence> sentences =
        [
            payments.Timing is PaymentTiming.BEGINNING_OF_PERIOD
                ? new(TB("The AI wants to find the interest rate of {0} equal payments of '{1}', each at the beginning of its period."), values)
                : new(TB("The AI wants to find the interest rate of {0} equal payments of '{1}', each at the end of its period."), values),
        ];

        if (!payments.PresentValue.IsZero)
            sentences.Add(new(TB("The amount at the start is '{0}'."), [ToolCallValue.Of(Show(payments.PresentValue, culture))]));

        if (!payments.FutureValue.IsZero)
            sentences.Add(new(TB("The amount at the end is '{0}'."), [ToolCallValue.Of(Show(payments.FutureValue, culture))]));

        return sentences;
    }

    private static List<ToolCallSentence> DescribeList(FinancialRequest request, CultureInfo culture)
    {
        List<ToolCallSentence> sentences = [DescribeOperation(request, culture)];
        var amounts = request.Payments.Groups.Take(MAX_SHOWN_AMOUNTS).Select(group => Show(group, culture)).ToList();
        sentences.Add(request.Payments.Groups.Count > MAX_SHOWN_AMOUNTS
            ? new(TB("There are {0} payments, beginning with {1}."), [ToolCallValue.Of(request.Payments.Count), ToolCallValue.List(amounts)])
            : new(TB("The payments are {0}."), [ToolCallValue.List(amounts)]));

        if (request.Payments.Rhythm is { } rhythm)
            sentences.Add(rhythm.Months > 0
                ? new(TB("The time between two regular payments in months is {0}."), [ToolCallValue.Of(rhythm.Months)])
                : new(TB("The time between two regular payments in weeks is {0}."), [ToolCallValue.Of(rhythm.Weeks)]));

        return sentences;
    }

    private static ToolCallSentence DescribeOperation(FinancialRequest request, CultureInfo culture) => request.Operation switch
    {
        FinancialOperation.NET_PRESENT_VALUE when request.DayCount is null => new(TB("The AI wants to calculate the net present value of payments at a discount rate of '{0}' per period."), [ToolCallValue.Of(RateArguments.Show(request.DiscountRate!, culture))]),
        FinancialOperation.NET_PRESENT_VALUE => new(TB("The AI wants to calculate the net present value of payments at a discount rate of '{0}' per year."), [ToolCallValue.Of(RateArguments.Show(request.DiscountRate!, culture))]),
        FinancialOperation.ANNUAL_PERCENTAGE_RATE => new ToolCallSentence(TB("The AI wants to calculate the annual percentage rate of a credit from its payments, as the law of the European Union defines it.")),
        _ => new ToolCallSentence(TB("The AI wants to find the internal rate of return of payments, i.e., every interest rate at which they are worth nothing in total.")),
    };

    /// <summary>
    /// A payment as the user reads it, such as 240 × -1,432.86 (1/31/2027).
    /// </summary>
    private static string Show(PaymentGroup group, CultureInfo culture)
    {
        var amount = Show(group.Amount, culture);
        var repeated = group.Count is 1 ? amount : $"{group.Count.ToString("N0", culture)} × {amount}";
        return group.Date is { } date ? $"{repeated} ({date.ToString("d", culture)})" : repeated;
    }

    private static string Show(EDecimal amount, CultureInfo culture) => amount.ToDecimal().ToString("#,##0.############", culture);
}