using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Finds every rate above -100% at which payments are worth nothing in total: the internal rate of return of cash flows, the
/// interest rate of equal payments, or the annual percentage rate of a credit. They differ in nothing but their times.
/// </summary>
/// <param name="request">The computation.</param>
/// <param name="token">The cancellation token of the computation.</param>
internal sealed class InterestRateComputation(FinancialRequest request, CancellationToken token)
{
    /// <summary>
    /// The most rates the result lists. Real investments have one, and rarely two or three.
    /// </summary>
    private const int MAX_RATES_SHOWN = 20;

    private const int DIGITS_OF_DOUBTS = 8;

    /// <summary>
    /// Below this rate, nearly everything is lost in every period. Such a rate solves the equation, but nobody means it.
    /// </summary>
    private static readonly EDecimal HARDLY_MEANINGFUL = EDecimal.FromString("-0.99");

    /// <summary>
    /// The rates at which the value is computed again when no rate was found, from a great loss to a great gain.
    /// </summary>
    private static readonly IReadOnlyList<EDecimal> SAMPLES = [..new[] { "-0.9", "-0.5", "-0.1", "0", "0.05", "0.1", "0.5", "1", "10" }.Select(EDecimal.FromString)];

    private readonly IReadOnlyList<CashFlow> flows = request.ToCashFlows();

    private readonly string nameOfRate = request.Operation switch
    {
        FinancialOperation.INTEREST_RATE => "interest rate",
        FinancialOperation.ANNUAL_PERCENTAGE_RATE => "annual percentage rate",
        _ => "internal rate of return",
    };

    /// <summary>
    /// Finds the rates and checks them.
    /// </summary>
    /// <returns>The result for the model.</returns>
    /// <exception cref="MathComputationException">Every rate would do.</exception>
    public JsonObject Compute()
    {
        var signs = this.FindSigns();
        if (signs.Count is 0)
            throw new MathComputationException($"The cash flows cancel each other out at every point in time, so they are worth 0 at every rate, and none of them is the {this.nameOfRate}.");

        var found = new InterestRateSearch(token).Find(this.flows);
        var shown = found.Rates.Take(MAX_RATES_SHOWN).ToList();

        var result = FinancialAnswer.Describe(request);
        result["rates"] = new JsonArray([..shown.Select(rate => request.Operation is FinancialOperation.ANNUAL_PERCENTAGE_RATE ? RateWriter.WriteAnnualPercentageRate(rate) : RateWriter.Write(rate, request.PeriodsPerYear))]);
        result["rates_count_per"] = request.IsPerYear ? "year" : "period";
        result["complete"] = found is { IsComplete: true, Doubts.Count: 0 } && shown.Count == found.Rates.Count;
        result["formula"] = FormulaWriter.WriteReference(request.IsPerYear ? InvestmentFormulas.NET_PRESENT_VALUE_OF_DATES : InvestmentFormulas.INTERNAL_RATE_OF_RETURN);
        result["assumptions"] = FinancialAnswer.Write(this.FindAssumptions());

        result["verification"] = this.Verify(shown).ResultName;
        string[] issues = [..this.FindIssues(found, signs)];
        if (issues.Length > 0)
            result["issues"] = FinancialAnswer.Write(issues);

        return result;
    }

    private IEnumerable<string> FindAssumptions()
    {
        if (request.EqualPayments is { } payments)
        {
            yield return $"Each payment is due at the {(payments.Timing is PaymentTiming.BEGINNING_OF_PERIOD ? "beginning" : "end")} of its period.";
            yield return "The present value is due at the start, and the future value at the end of the last period.";
            yield break;
        }

        var hasDates = request.Payments.FirstDate is not null;
        if (!hasDates)
            yield return "The first cash flow is due at the start, and each further one is due one period after the one before.";

        if (request.Operation is not FinancialOperation.ANNUAL_PERCENTAGE_RATE)
        {
            if (hasDates)
                yield return "Each rate is an effective rate per year.";

            yield break;
        }

        var unit = request.Payments.Rhythm switch
        {
            { Months: 0 } => "weeks, of which a year has 52",
            { Months: 12 } => "years",
            _ => "equal months",
        };

        yield return $"Time is counted as the law of the European Union demands: in whole {unit}{(hasDates ? ", and the days which are left as a part of the year which ends with them" : string.Empty)}.";
        yield return "The rate covers exactly these cash flows. The tool does not check whether all costs are among them which the law counts.";
        yield return "For a credit whose amounts, dates, or duration are still open, the law has assumptions of its own, which the tool does not make.";
    }

    /// <summary>
    /// The sign of what is paid at each point in time, without those where nothing is.
    /// </summary>
    private List<int> FindSigns() => this.flows
        .GroupBy(flow => flow.Time.ToLowestTerms())
        .OrderBy(group => group.Key)
        .Select(group => group.Aggregate(EDecimal.Zero, (sum, flow) => sum.Add(flow.Amount)).Sign)
        .Where(sign => sign is not 0)
        .ToList();

    /// <summary>
    /// Computes the value of the cash flows in another way, with many digits: it changes its sign at every rate, and never when there is none.
    /// </summary>
    private SymbolicVerification Verify(IReadOnlyList<InterestRate> rates)
    {
        var value = new PresentValue(this.flows, token);
        if (rates.Count is 0)
            return SAMPLES.Select(rate => value.At(rate).Sign).Distinct().ToList() is [not 0] ? SymbolicVerification.PASSED : SymbolicVerification.NOT_POSSIBLE;

        return rates.Select(VerifyRate).Aggregate(SymbolicResultCheck.Combined);

        // An exact rate was put into the equation without any rounding, see ExactInterestRate:
        SymbolicVerification VerifyRate(InterestRate rate) => rate.Exact is not null
            ? SymbolicVerification.PROVED
            : (value.At(rate.Low).Sign * value.At(rate.High).Sign) switch
            {
                -1 => SymbolicVerification.PASSED,
                1 => SymbolicVerification.FAILED,
                _ => SymbolicVerification.NOT_POSSIBLE,
            };
    }

    private IEnumerable<string> FindIssues(InterestRates found, List<int> signs)
    {
        var changes = signs.Zip(signs.Skip(1)).Count(pair => pair.First != pair.Second);
        var isComplete = found is { IsComplete: true, Doubts.Count: 0 };
        if (found.Rates.Count is 0 && isComplete)
            yield return $"There is no {this.nameOfRate}: at every rate above -100%, the cash flows are worth {(new PresentValue(this.flows, token).At(EDecimal.Zero).Sign > 0 ? "more" : "less")} than 0.";

        if (found.Rates.Count > 1)
            yield return string.Create(CultureInfo.InvariantCulture, $"The cash flows change their sign {changes} times, and {found.Rates.Count} rates solve the equation. None of them alone tells whether the cash flows are worth it; their net present value at the rate which somebody asks for does.");

        if (found.Rates.Count is 1 && changes > 1 && isComplete)
            yield return string.Create(CultureInfo.InvariantCulture, $"The cash flows change their sign {changes} times, so there could be several rates, but there is no other one above -100%.");

        if (found.Rates.Count > MAX_RATES_SHOWN)
            yield return string.Create(CultureInfo.InvariantCulture, $"Only the {MAX_RATES_SHOWN} smallest of the {found.Rates.Count} rates are listed.");

        if (found.Rates.Any(rate => rate.High.CompareTo(HARDLY_MEANINGFUL) < 0))
            yield return "A rate below -99% solves the equation, but hardly has a meaning.";

        foreach (var doubt in found.Doubts)
        {
            var range = $"{MathFormatting.FormatDecimal(doubt.Low, DIGITS_OF_DOUBTS)} and {MathFormatting.FormatDecimal(doubt.High, DIGITS_OF_DOUBTS)}";
            yield return doubt.HasRate
                ? $"Between {range}, there is at least one more rate, but rounding hides where."
                : $"Between {range}, the value of the cash flows comes so close to 0 that rounding hides whether there is another rate.";
        }

        if (!found.IsComplete)
            yield return "The search was stopped after too many steps, so there may be rates which are not listed.";
    }
}