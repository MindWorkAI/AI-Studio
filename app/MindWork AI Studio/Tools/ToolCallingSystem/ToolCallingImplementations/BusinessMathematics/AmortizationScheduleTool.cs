using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Computes the repayment schedule of a loan, which the user gets as a table below the answer.
/// </summary>
/// <remarks>
/// A schedule has hundreds of rows which depend on each other, so a model cannot write one without mistakes, and no formula
/// gives the amounts of a bank, which rounds every payment. Like the other tools of its collection, it computes locally,
/// asks for every convention which changes the result, and states them in its answer.<br/><br/>
/// Its result holds nothing but numbers, and sentences of its own, so it needs no prompt injection filter, and nothing leaves
/// AI Studio. The tool belongs to the Business Mathematics collection, see BusinessMathematicsToolCollection.
/// </remarks>
public sealed class AmortizationScheduleTool(MathComputationService computationService) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AmortizationScheduleTool).Namespace, nameof(AmortizationScheduleTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(AmortizationScheduleTool).Namespace, nameof(AmortizationScheduleTool));

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `amortization_schedule` for the repayment schedule of a loan, and for everything which follows from one: what is still owed after some years, all interest together or within a year, when the loan is paid off, and what extra payments change. Never write a schedule or add up interest yourself.";

    /// <summary>
    /// How many extra payments the user reads who confirms the call.
    /// </summary>
    private const int MAX_SHOWN_EXTRA_PAYMENTS = 12;

    public string ImplementationKey => ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Business Mathematics collection states it, see BusinessMathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}}
                                   - `{{AmortizationArguments.ANNUAL_RATE}}` is the nominal rate per year, in German "Sollzins", as a fraction: 3.5% is `0.035`. Never take the annual percentage rate of a credit, in German "Effektivzins", for it.
                                   - With `equal_payments`, pass what the user knows: `{{AmortizationArguments.NUMBER_OF_PAYMENTS}}` alone pays the loan off within this time, `{{AmortizationArguments.PAYMENT}}` alone goes on until it is paid off, and `{{AmortizationArguments.INITIAL_REPAYMENT_RATE}}` is for "3.5% interest and 2% repayment", in German "2 % anfängliche Tilgung".
                                   - For the balance at the end of a fixed interest period, pass `{{AmortizationArguments.NUMBER_OF_PAYMENTS}}` for this period, such as 120 for ten years of monthly payments, together with the payment or the initial repayment. `remaining_balance` is what is still owed then.
                                   - Unless the user says otherwise, a loan is paid at the `end_of_period`, and a bank rounds to `cents`. Take both, and say so. Ask for everything else which is missing, such as the rate or the term.
                                   - Pass `{{AmortizationArguments.FIRST_PAYMENT_DATE}}` when the user names it. The table then has the date of each payment, and `years` has the sums of each calendar year, e.g., for a tax return. Otherwise `years` counts from the start of the loan.
                                   - `{{AmortizationArguments.EXTRA_PAYMENT_PERIODS}}` names the payments together with which something is repaid in addition: for 5,000 at the end of each of the first three years of monthly payments, they are `[12, 24, 36]` with the amounts `[5000, 5000, 5000]`. To show what they save, call the tool once with and once without them.
                                   - `stored_result` is the ID of the whole table, which the user sees together with your answer, and can export as an Excel file. So never write its rows into your answer. Sum up what matters instead: the payment, the term, all interest, and what is still owed. To look up single payments, read the table by this ID.
                                   - Without a `stored_result`, `schedule` has the rows of a short schedule, for a table in your answer.
                                   - Mention the `assumptions` in your answer, and what `issues` says.
                                   - `verification` says how the schedule was checked: `passed` or `failed`. Never present a schedule with `failed` as correct.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID,
            DescriptionForLLM = "Compute the repayment schedule (amortization schedule, Tilgungsplan) of a loan or a mortgage locally: the payment, interest, principal, and balance of every payment, as a table for the user, with the sums of each year. It takes equal payments (annuity loan), equal principal, and interest-only loans, a fixed interest period with a remaining balance, and extra payments, and rounds as banks do. The schedule states its conventions and is checked.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredNumber(AmortizationArguments.LOAN_AMOUNT, "The amount of the loan, above 0, e.g., 200000.")
                .RequiredString(AmortizationArguments.ANNUAL_RATE, "The nominal interest rate per year as a fraction, either a number, e.g., 0.035 for 3.5%, or a formula. Each period bears its part of it, e.g., a twelfth. An effective rate per year, such as 3.5%, is 12*(1.035^(1/12) - 1) as a nominal one for monthly payments.")
                .RequiredInteger(AmortizationArguments.PERIODS_PER_YEAR, $"How many payments a year has, e.g., 12 for monthly ones. With {AmortizationArguments.FIRST_PAYMENT_DATE}, one of {FinancialArguments.KNOWN_PERIODS_PER_YEAR}.")
                .RequiredEnum(AmortizationArguments.REPAYMENT, "How the payments repay the loan. equal_payments is the annuity loan, the usual mortgage: every payment is the same, and contains less interest and more principal each time. equal_principal repays the same part each time, so the payments fall. interest_only pays only interest, and the whole loan with the last payment.", AmortizationArguments.REPAYMENT_NAMES)
                .RequiredEnum(AmortizationArguments.PAYMENT_TIMING, "When each payment is due. Nearly every loan is paid at the end of each period.", FinancialArguments.TIMING_NAMES)
                .RequiredEnum(ScheduleAmounts.ROUNDING, "Whether amounts are rounded. cents rounds every amount to the smallest unit of the currency, as banks do, and the last payment takes what is left. none rounds nothing, as a formula does.", ScheduleAmounts.ROUNDING_NAMES)
                .RequiredIntegerArray(AmortizationArguments.EXTRA_PAYMENT_PERIODS, "The numbers of the payments together with which something is repaid in addition, the first payment being 1, e.g., [12, 24]. An empty list for none.")
                .RequiredNumberArray(AmortizationArguments.EXTRA_PAYMENT_AMOUNTS, $"What is repaid in addition, with one amount for each number of {AmortizationArguments.EXTRA_PAYMENT_PERIODS}, e.g., [5000, 5000]. An empty list for none.")
                .OptionalInteger(AmortizationArguments.NUMBER_OF_PAYMENTS, $"How many payments there are, e.g., 300 for 25 years of monthly payments, at most {MathLimits.MAX_PAYMENTS}. Required for equal_principal and interest_only. With equal_payments, the payment follows from it, unless {AmortizationArguments.PAYMENT} or {AmortizationArguments.INITIAL_REPAYMENT_RATE} is given: then the schedule ends after this number, and a balance may remain. Leave it out to go on until the loan is paid off.")
                .OptionalNumber(AmortizationArguments.PAYMENT, $"Only for equal_payments: the amount of each payment, interest included, above 0. Leave it out when it follows from {AmortizationArguments.NUMBER_OF_PAYMENTS} or {AmortizationArguments.INITIAL_REPAYMENT_RATE}.")
                .OptionalString(AmortizationArguments.INITIAL_REPAYMENT_RATE, $"Only for equal_payments, and not together with {AmortizationArguments.PAYMENT}: the initial repayment per year as a fraction of the loan, e.g., 0.02 for 2%. Each payment is then the interest and this repayment for one period of the first year.")
                .OptionalString(AmortizationArguments.FIRST_PAYMENT_DATE, "When the first payment is due, e.g., 2027-01-31. Leave it out when nobody named it.")
                .OptionalString(ScheduleAmounts.CURRENCY, "The code of the currency with three letters, e.g., EUR, for the table and the rounding. Leave it out when nobody named the currency.")
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_AMORTIZATION_SCHEDULE;

    // Everything is computed locally:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Repayment Schedule");

    public string GetDescription() => TA("Lets the AI calculate the repayment schedule of a loan, such as a mortgage, with every payment, its interest, and what is still owed, also with extra payments. You get the schedule as a table below the answer, which you can save as an Excel file. Everything is computed and checked right on your computer.");

    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolCallDescription?>(new([..Describe(AmortizationArguments.Read(arguments), I18N.I.Culture)]));

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = AmortizationArguments.Read(arguments);
        var answer = await computationService.ComputeAsync(computationToken => new AmortizationComputation(request, computationToken).Compute(), token);
        return await answer.FinishAsync(context, token);
    }

    /// <summary>
    /// Says what the call is about to do, for the user who confirms it.
    /// </summary>
    private static IEnumerable<ToolCallSentence> Describe(AmortizationRequest request, CultureInfo culture)
    {
        var money = request.Amounts.Money;
        ToolCallValue[] loan = [ToolCallValue.Of(money.Show(request.LoanAmount, culture)), ToolCallValue.Of(RateArguments.Show(request.AnnualRate, culture))];
        yield return request.Repayment switch
        {
            RepaymentKind.EQUAL_PRINCIPAL => new(TB("The AI wants to calculate the repayment schedule of a loan of '{0}' with an interest rate of '{1}' per year, of which each payment repays the same part."), loan),
            RepaymentKind.INTEREST_ONLY => new(TB("The AI wants to calculate the repayment schedule of a loan of '{0}' with an interest rate of '{1}' per year, which is repaid as a whole with the last payment."), loan),
            _ => new(TB("The AI wants to calculate the repayment schedule of a loan of '{0}' with an interest rate of '{1}' per year, which is repaid in equal payments."), loan),
        };

        yield return request.Timing is PaymentTiming.BEGINNING_OF_PERIOD
            ? new(TB("The number of payments per year is {0}, each due at the beginning of its period."), [ToolCallValue.Of(request.PeriodsPerYear)])
            : new(TB("The number of payments per year is {0}, each due at the end of its period."), [ToolCallValue.Of(request.PeriodsPerYear)]);

        if (request.NumberOfPayments is { } number)
            yield return new(TB("The total number of payments is {0}."), [ToolCallValue.Of(number)]);

        if (request.Payment is { } payment)
            yield return new(TB("Each payment is '{0}'."), [ToolCallValue.Of(money.Show(payment, culture))]);

        if (request.InitialRepaymentRate is { } initialRepaymentRate)
            yield return new(TB("The initial repayment is '{0}' of the loan per year."), [ToolCallValue.Of(RateArguments.Show(initialRepaymentRate, culture))]);

        if (request.FirstPaymentDate is { } date)
            yield return new(TB("The first payment is due on {0}."), [ToolCallValue.Of(date.ToString("d", culture))]);

        if (request.ExtraPayments.Count is 0)
            yield break;

        var extraPayments = request.ExtraPayments.OrderBy(pair => pair.Key).Take(MAX_SHOWN_EXTRA_PAYMENTS).Select(pair => $"{money.Show(pair.Value, culture)} ({pair.Key.ToString("N0", culture)})").ToList();
        yield return request.ExtraPayments.Count > MAX_SHOWN_EXTRA_PAYMENTS
            ? new(TB("There are {0} extra payments, beginning with {1}. The number in brackets says with which payment each of them is due."), [ToolCallValue.Of(request.ExtraPayments.Count), ToolCallValue.List(extraPayments)])
            : new(TB("The extra payments are {0}. The number in brackets says with which payment each of them is due."), [ToolCallValue.List(extraPayments)]);
    }
}
