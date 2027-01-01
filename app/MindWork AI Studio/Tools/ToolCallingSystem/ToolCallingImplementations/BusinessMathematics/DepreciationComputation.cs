using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Computes the depreciation schedule of an asset, and words it for the model and for the user.
/// </summary>
/// <param name="request">The asset.</param>
/// <param name="token">The cancellation token of the computation.</param>
internal sealed class DepreciationComputation(DepreciationRequest request, CancellationToken token)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DepreciationComputation).Namespace, nameof(DepreciationComputation));

    private const int SHOWN_DIGITS = 15;

    private readonly ScheduleAmounts amounts = request.Amounts;

    /// <summary>
    /// Computes the schedule and checks it.
    /// </summary>
    /// <returns>The answer, whose table is not stored yet.</returns>
    /// <exception cref="MathComputationException">The rate cannot be read, or takes nothing.</exception>
    public ScheduleAnswer Compute()
    {
        var rate = request.Rate is { } text ? RateArguments.Evaluate(text, DepreciationArguments.RATE, token) : null;
        if (rate is not null)
            DepreciationArguments.CheckRate(rate, message => new MathComputationException(message));

        var plan = new DepreciationSchedule(new(request.Cost, request.ResidualValue, request.Method)
        {
            UsefulLifeInMonths = request.UsefulLifeInMonths,
            MonthsInFirstYear = request.MonthsInFirstYear,
            Rate = rate,
            Outputs = request.Outputs,
            TotalOutput = request.TotalOutput,
            Decimals = this.amounts.Decimals,
        }).Compute();

        var verification = DepreciationPlanCheck.Confirms(plan) ? SymbolicVerification.PASSED : SymbolicVerification.FAILED;
        return new(this.Summarize(plan), this.CreateTable(plan), verification, [..this.FindIssues(plan)]);
    }

    private bool IsByOutput => request.Method is DepreciationMethod.UNITS_OF_PRODUCTION;

    private JsonObject Summarize(DepreciationPlan plan)
    {
        var summary = new JsonObject
        {
            ["cost"] = this.Write(request.Cost),
            ["residual_value"] = this.Write(request.ResidualValue),
            ["method"] = request.Method.Name,
            ["useful_life_in_months"] = request.UsefulLifeInMonths,
            ["rounding"] = this.amounts.RoundingName,
        };

        if (this.amounts.Money.Currency is { } currency)
            summary["currency"] = currency;

        if (plan.Rate is { } rate)
            summary["rate"] = MathFormatting.FormatDecimal(rate, SHOWN_DIGITS);

        if (this.IsByOutput)
            summary["total_output"] = MathFormatting.FormatDecimal(request.TotalOutput, SHOWN_DIGITS);

        if (FirstEvenYear(plan) is { } evenYear)
        {
            if (request.Method is DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE)
                summary["first_straight_line_year"] = request.NameOf(evenYear.Number);
            else if (plan.Years.FirstOrDefault(year => year.Months is DepreciationSchedule.MONTHS_PER_YEAR) is { } fullYear)
                summary["depreciation_of_a_full_year"] = this.Write(fullYear.Amount);
        }

        summary["total_depreciation"] = this.Write(plan.TotalAmount);
        summary["final_book_value"] = this.Write(plan.ClosingValue);
        summary["formula"] = FormulaWriter.WriteReference(this.FindFormula());
        summary["assumptions"] = FinancialAnswer.Write(this.FindAssumptions(plan));
        return summary;
    }

    private Formula FindFormula() => request switch
    {
        { Method: DepreciationMethod.STRAIGHT_LINE } => DepreciationFormulas.STRAIGHT_LINE,
        { Method: DepreciationMethod.UNITS_OF_PRODUCTION } => DepreciationFormulas.UNITS_OF_PRODUCTION,
        { Rate: null } => DepreciationFormulas.DECLINING_BALANCE_RATE,
        _ => DepreciationFormulas.DECLINING_BALANCE,
    };

    private static DepreciationYear? FirstEvenYear(DepreciationPlan plan) => plan.Years.FirstOrDefault(year => year.IsStraightLine);

    private ScheduleTable CreateTable(DepreciationPlan plan)
    {
        List<ScheduleColumn<DepreciationYear>> columns =
        [
            new("year", new(TB("Year"), TableColumnType.NUMBER, ScheduleTable.PLAIN_NUMBERS), year => request.NameOf(year.Number).ToString(CultureInfo.InvariantCulture)),
            this.AmountColumn("opening_book_value", TB("Book value at the start"), year => year.OpeningValue),
            this.AmountColumn("depreciation", TB("Depreciation"), year => year.Amount),
            this.AmountColumn("closing_book_value", TB("Book value at the end"), year => year.ClosingValue),
        ];

        if (this.IsByOutput)
            columns.Insert(1, new("output", new(TB("Output"), TableColumnType.NUMBER), year => MathFormatting.FormatDecimal(request.Outputs[year.Number - 1], SHOWN_DIGITS)));

        if (plan.Years.Any(year => year.Months is not DepreciationSchedule.MONTHS_PER_YEAR))
            columns.Insert(1, new("months", new(TB("Months"), TableColumnType.NUMBER, ScheduleTable.PLAIN_NUMBERS), year => year.Months.ToString(CultureInfo.InvariantCulture)));

        return ScheduleTable.Of(ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID, request.Method.Name, columns, plan.Years);
    }

    private ScheduleColumn<DepreciationYear> AmountColumn(string key, string name, Func<DepreciationYear, EDecimal> amountOf) =>
        new(key, new(name, TableColumnType.NUMBER, this.amounts.Money.ColumnFormat), year => this.Write(amountOf(year)));

    private IEnumerable<string> FindAssumptions(DepreciationPlan plan)
    {
        if (this.IsByOutput)
            yield return "Every year takes its part of the total output. What a year takes does not depend on the useful life.";
        else if (plan.Years.All(year => year.Months is DepreciationSchedule.MONTHS_PER_YEAR))
            yield return "Every year counts as a full one.";
        else
            yield return string.Create(CultureInfo.InvariantCulture, $"The first year counts with {plan.Years[0].Months} of its {DepreciationSchedule.MONTHS_PER_YEAR} months, and the last one with {plan.Years[^1].Months}. Such a year takes as many twelfths of a full one.");

        if (request.Method.HasRate && request.Rate is null)
            yield return "The rate follows from the residual value and the useful life. It is not rounded, while the function DB of spreadsheet programs rounds it to 3 decimal places.";

        if (request.Method is DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE)
            yield return FirstEvenYear(plan) is { } year
                ? string.Create(CultureInfo.InvariantCulture, $"From year {request.NameOf(year.Number)} on, the book value is spread evenly over the months which are left, since this takes more than the rate.")
                : "The rate takes more than an even share in every year, so the method never changes.";

        yield return this.amounts.Assumption;
        yield return "No tax law was applied: neither the useful life nor the rate was compared with what a tax office accepts.";
    }

    private IEnumerable<string> FindIssues(DepreciationPlan plan)
    {
        if (plan.ClosingValue.CompareTo(request.ResidualValue) > 0)
            yield return request.Method is DepreciationMethod.DECLINING_BALANCE
                ? $"At the end, the book value is {this.Write(plan.ClosingValue)} and not the residual value of {this.Write(request.ResidualValue)}, since a declining balance takes only a share of what is left."
                : $"After the years of '{DepreciationArguments.OUTPUTS}', the book value is {this.Write(plan.ClosingValue)}. The residual value of {this.Write(request.ResidualValue)} is reached once the total output is used up.";

        if (plan.Years.FirstOrDefault(year => year.ClosingValue.CompareTo(request.ResidualValue) is 0) is { } lastUsefulYear && lastUsefulYear.Number < plan.Years.Count)
            yield return string.Create(CultureInfo.InvariantCulture, $"The residual value is reached in year {request.NameOf(lastUsefulYear.Number)}, so the years after it take nothing.");

        if (this.IsByOutput && request.Outputs.Aggregate(EDecimal.Zero, (sum, output) => sum.Add(output)) is { } used && used.CompareTo(request.TotalOutput) > 0)
            yield return $"The values of '{DepreciationArguments.OUTPUTS}' add up to {MathFormatting.FormatDecimal(used, SHOWN_DIGITS)}, which is more than the total output of {MathFormatting.FormatDecimal(request.TotalOutput, SHOWN_DIGITS)}. Nothing is taken beyond the residual value.";
    }

    private string Write(EDecimal amount) => this.amounts.Write(amount);
}