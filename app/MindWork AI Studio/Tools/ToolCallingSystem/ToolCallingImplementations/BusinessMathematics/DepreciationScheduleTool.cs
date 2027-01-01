using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Computes the depreciation schedule of an asset, which the user gets as a table below the answer.
/// </summary>
/// <remarks>
/// The tool knows no tax law, which differs by country and changes every few years: it computes with the useful life and the
/// rate it gets, and says so in its answer.<br/><br/>
/// Its result holds nothing but numbers, and sentences of its own, so it needs no prompt injection filter, and nothing leaves
/// AI Studio. The tool belongs to the Business Mathematics collection, see BusinessMathematicsToolCollection.
/// </remarks>
public sealed class DepreciationScheduleTool(MathComputationService computationService) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DepreciationScheduleTool).Namespace, nameof(DepreciationScheduleTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(DepreciationScheduleTool).Namespace, nameof(DepreciationScheduleTool));

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `depreciation_schedule` for how an asset loses its value over several years, such as a machine, a car, or a building: what each year takes, and the book value at the end of it. Never write such a schedule yourself.";

    /// <summary>
    /// How many outputs the user reads who confirms the call.
    /// </summary>
    private const int MAX_SHOWN_OUTPUTS = 12;

    public string ImplementationKey => ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Business Mathematics collection states it, see BusinessMathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}}
                                   - Take the `{{DepreciationArguments.USEFUL_LIFE}}`, and the `{{DepreciationArguments.RATE}}` of a declining balance, from the user, and ask for them when they are missing. A rate of the straight-line method is given as a useful life: 3% per year are 1/0.03, i.e., 33.33 years.
                                   - `{{DepreciationArguments.RESIDUAL_VALUE}}` is 0 unless the user names one. Say so.
                                   - `{{DepreciationArguments.MONTHS_IN_FIRST_YEAR}}` counts from the month of the purchase to the end of the year, this month included: 12 for January, 3 for October. Without a date, take 12, and say so.
                                   - The double-declining balance has the `{{DepreciationArguments.RATE}}` 2 divided by the useful life, such as `0.2` for 10 years. When an asset changes from a declining balance to even amounts, use `declining_balance_then_straight_line`, which changes as soon as even amounts take more.
                                   - The tool knows no tax law. When the schedule is for a tax return, tell the user to check the useful life and the rate with the rules of their country.
                                   - `stored_result` is the ID of the whole table, which the user sees together with your answer, and can export as an Excel file. So never write all of its rows into your answer. To look up single years, read the table by this ID.
                                   - Without a `stored_result`, `schedule` has the rows, for a table in your answer.
                                   - Mention the `assumptions` in your answer, and what `issues` says.
                                   - `verification` says how the schedule was checked: `passed` or `failed`. Never present a schedule with `failed` as correct.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID,
            DescriptionForLLM = "Compute the depreciation schedule (Abschreibungsplan, AfA) of an asset locally: the depreciation and the book value of every year, as a table for the user. It takes the straight-line method, a declining balance, also with the change to straight-line amounts, and units of production, as well as a first year which does not count in full. The schedule states its conventions and is checked. It applies no tax law.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredNumber(DepreciationArguments.COST, "What the asset cost to buy or make, above 0, e.g., 50000.")
                .RequiredNumber(DepreciationArguments.RESIDUAL_VALUE, "What the asset is worth at the end of its useful life, below the cost. 0 when nothing is left.")
                .RequiredNumber(DepreciationArguments.USEFUL_LIFE, $"The useful life in years, at most {MathLimits.MAX_USEFUL_LIFE}, e.g., 10. It is a whole number of months: 8.5 are 8 years and 6 months, and 33.33 are 33 years and 4 months. With units_of_production, it has at least as many years as {DepreciationArguments.OUTPUTS}.")
                .RequiredEnum(DepreciationArguments.METHOD, "How the asset loses its value. straight_line takes the same amount every year. declining_balance takes the same share of the book value every year, so the amounts fall. declining_balance_then_straight_line begins like this, and spreads the rest evenly as soon as that takes more. units_of_production takes as much as the asset was used.", DepreciationArguments.METHOD_NAMES)
                .RequiredInteger(DepreciationArguments.MONTHS_IN_FIRST_YEAR, "How many months of the first year count, from 1 to 12. 12 for a full year, and for units_of_production. The months which are missing follow in a year at the end.")
                .RequiredEnum(ScheduleAmounts.ROUNDING, "Whether amounts are rounded. cents rounds every amount to the smallest unit of the currency, as accounting does. none rounds nothing, as a formula does.", ScheduleAmounts.ROUNDING_NAMES)
                .RequiredNumberArray(DepreciationArguments.OUTPUTS, "Only for units_of_production: how much the asset was used in each year, in any unit, e.g., [12000, 15000] machine hours. An empty list for every other method.")
                .OptionalString(DepreciationArguments.RATE, $"Only for a declining balance: the share of the book value which a full year takes, as a fraction, either a number, e.g., 0.2 for 20%, or a formula such as 2/7. Required for declining_balance_then_straight_line. Leave it out with declining_balance to reach the {DepreciationArguments.RESIDUAL_VALUE}, which has to be above 0 then.")
                .OptionalNumber(DepreciationArguments.TOTAL_OUTPUT, $"Only for units_of_production: how much the asset can be used over its whole life, in the unit of {DepreciationArguments.OUTPUTS}. Leave it out when {DepreciationArguments.OUTPUTS} has every year: then it is their sum.")
                .OptionalInteger(DepreciationArguments.FIRST_YEAR, "The year in which the schedule begins, e.g., 2027, so that the table names the years. Leave it out when nobody named it.")
                .OptionalString(ScheduleAmounts.CURRENCY, "The code of the currency with three letters, e.g., EUR, for the table and the rounding. Leave it out when nobody named the currency.")
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_DEPRECIATION_SCHEDULE;

    // Everything is computed locally:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Depreciation Schedule");

    public string GetDescription() => TA("Lets the AI calculate how an asset loses its value, such as a machine, a car, or a building: what each year takes, and the book value at the end of it. You get the schedule as a table below the answer, which you can save as an Excel file. Everything is computed and checked right on your computer. Tax rules are not checked.");

    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
        ValueTask.FromResult<ToolCallDescription?>(new([..Describe(DepreciationArguments.Read(arguments), I18N.I.Culture)]));

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = DepreciationArguments.Read(arguments);
        var answer = await computationService.ComputeAsync(computationToken => new DepreciationComputation(request, computationToken).Compute(), token);
        return await answer.FinishAsync(context, token);
    }

    /// <summary>
    /// Says what the call is about to do, for the user who confirms it.
    /// </summary>
    private static IEnumerable<ToolCallSentence> Describe(DepreciationRequest request, CultureInfo culture)
    {
        var money = request.Amounts.Money;
        yield return new(TB("The AI wants to calculate the depreciation schedule of an asset which cost '{0}' and is worth '{1}' at the end."), [ToolCallValue.Of(money.Show(request.Cost, culture)), ToolCallValue.Of(money.Show(request.ResidualValue, culture))]);
        if (request.Method is DepreciationMethod.UNITS_OF_PRODUCTION)
        {
            var outputs = request.Outputs.Take(MAX_SHOWN_OUTPUTS).Select(output => MoneyFormat.ShowNumber(output, culture)).ToList();
            yield return request.Outputs.Count > MAX_SHOWN_OUTPUTS
                ? new(TB("Each year takes as much as the asset is used. There are {0} years, whose use begins with {1}."), [ToolCallValue.Of(request.Outputs.Count), ToolCallValue.List(outputs)])
                : new(TB("Each year takes as much as the asset is used. The use of the years is {0}."), [ToolCallValue.List(outputs)]);

            yield return new(TB("Over its whole life, the asset can be used {0}."), [ToolCallValue.Of(MoneyFormat.ShowNumber(request.TotalOutput, culture))]);
        }
        else
        {
            var rate = request.Rate is { } text ? RateArguments.Show(text, culture) : null;
            yield return request.Method switch
            {
                DepreciationMethod.DECLINING_BALANCE when rate is null => new(TB("Each year takes the same share of the book value, so that the value at the end is reached.")),
                DepreciationMethod.DECLINING_BALANCE => new(TB("Each year takes '{0}' of the book value."), [ToolCallValue.Of(rate)]),
                DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE => new(TB("Each year takes '{0}' of the book value, until spreading the rest evenly takes more."), [ToolCallValue.Of(rate!)]),
                _ => new(TB("Each year takes the same amount.")),
            };

            yield return new(TB("The useful life in months is {0}. The number of months which count in the first year is {1}."), [ToolCallValue.Of(request.UsefulLifeInMonths), ToolCallValue.Of(Math.Min(request.MonthsInFirstYear, request.UsefulLifeInMonths))]);
        }

        if (request.FirstYear is { } firstYear)
            yield return new(TB("The schedule begins in the year {0}."), [ToolCallValue.Of(firstYear.ToString(CultureInfo.InvariantCulture))]);
    }
}
