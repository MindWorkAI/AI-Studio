using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Checks a depreciation schedule in another way than it was computed: every book value follows from the cost in a single step.
/// </summary>
public static class DepreciationPlanCheck
{
    private const int DIGITS = 80;

    /// <summary>
    /// By which part of the cost a book value may be off, which covers the digits of every step.
    /// </summary>
    private static readonly EDecimal TOLERANCE = EDecimal.FromString("1E-50");

    private static readonly EDecimal HALF = EDecimal.FromString("0.5");

    private static readonly EContext CONTEXT = PrecisionContexts.Of(DIGITS);

    /// <summary>
    /// Whether the schedule is right.
    /// </summary>
    /// <remarks>
    /// Each rounded amount is off by half a cent at most, so the book value after some years may be off by as many half cents.
    /// </remarks>
    /// <param name="plan">The schedule.</param>
    public static bool Confirms(DepreciationPlan plan)
    {
        var terms = plan.Terms;
        var tolerance = terms.Cost.Multiply(TOLERANCE);
        var half = terms.Decimals is { } decimals ? HALF.ScaleByPowerOfTen(-decimals) : EDecimal.Zero;
        var expectedValues = terms.Method is DepreciationMethod.UNITS_OF_PRODUCTION ? ExpectByOutput(terms) : ExpectByTime(plan);

        return plan.TotalAmount.Add(plan.ClosingValue).Subtract(terms.Cost).Abs().CompareTo(tolerance) <= 0
            && plan.Years.Zip(expectedValues).All(pair => IsExpected(pair.First, EDecimal.Max(pair.Second, terms.ResidualValue), half.Multiply(pair.First.Number).Add(tolerance)))
            && (terms.Method is not DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE || TakesTheLargerAmounts(plan, half, tolerance));

        bool IsExpected(DepreciationYear year, EDecimal expected, EDecimal maximumDifference) =>
            year.ClosingValue.CompareTo(terms.ResidualValue) >= 0 && year.ClosingValue.Subtract(expected).Abs().CompareTo(maximumDifference) <= 0;
    }

    private static IEnumerable<EDecimal> ExpectByOutput(DepreciationTerms terms)
    {
        var used = EDecimal.Zero;
        foreach (var output in terms.Outputs)
        {
            used = used.Add(output);
            yield return terms.Cost.Subtract(terms.Cost.Subtract(terms.ResidualValue).Multiply(used).Divide(terms.TotalOutput, CONTEXT));
        }
    }

    private static IEnumerable<EDecimal> ExpectByTime(DepreciationPlan plan)
    {
        var terms = plan.Terms;
        var rate = plan.Rate ?? EDecimal.Zero;
        var value = terms.Cost;
        var monthsOfDecline = 0;
        var months = 0;
        var fullYears = 0;
        var shorterYears = EDecimal.One;
        foreach (var year in plan.Years)
        {
            months += year.Months;
            if (year.IsStraightLine)
            {
                var lost = value.Subtract(terms.ResidualValue).Multiply(months - monthsOfDecline).Divide(EDecimal.FromInt32(terms.UsefulLifeInMonths - monthsOfDecline), CONTEXT);
                yield return value.Subtract(lost);
                continue;
            }

            // All full years are a single power, and only the first and the last year may be shorter:
            if (year.Months is DepreciationSchedule.MONTHS_PER_YEAR)
                fullYears++;
            else
                shorterYears = shorterYears.Multiply(EDecimal.One.Subtract(rate.Multiply(year.Months).Divide(EDecimal.FromInt32(DepreciationSchedule.MONTHS_PER_YEAR), CONTEXT)), CONTEXT);

            var valueOfDecline = terms.Cost.Multiply(EDecimal.One.Subtract(rate).Pow(EDecimal.FromInt32(fullYears), CONTEXT), CONTEXT).Multiply(shorterYears, CONTEXT);
            value = EDecimal.Max(valueOfDecline, terms.ResidualValue);
            monthsOfDecline = months;
            yield return valueOfDecline;
        }
    }

    /// <summary>
    /// Whether every year takes the larger one of the two amounts it could take: the share of the book value, and an even share of the rest. Hence, the change to even years comes at the right time.
    /// </summary>
    private static bool TakesTheLargerAmounts(DepreciationPlan plan, EDecimal half, EDecimal tolerance)
    {
        var terms = plan.Terms;
        var monthsLeft = terms.UsefulLifeInMonths;
        foreach (var year in plan.Years)
        {
            var rest = year.OpeningValue.Subtract(terms.ResidualValue);
            var evenShare = rest.Multiply(year.Months).Divide(EDecimal.FromInt32(monthsLeft), CONTEXT);
            var shareOfBookValue = year.OpeningValue.Multiply(plan.Rate).Multiply(year.Months).Divide(EDecimal.FromInt32(DepreciationSchedule.MONTHS_PER_YEAR), CONTEXT);
            var expected = EDecimal.Min(rest, EDecimal.Max(evenShare, shareOfBookValue));
            if (year.Amount.Subtract(expected).Abs().CompareTo(half.Multiply(plan.Years.Count).Add(tolerance)) > 0)
                return false;

            monthsLeft -= year.Months;
        }

        return true;
    }
}
