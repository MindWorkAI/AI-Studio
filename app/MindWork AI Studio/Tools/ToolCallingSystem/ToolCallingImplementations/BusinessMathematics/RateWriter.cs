using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Writes an interest rate which a tool found, with its certain digits, and per year as well.
/// </summary>
/// <remarks>
/// Use it inside a computation of MathComputationService.
/// </remarks>
internal static class RateWriter
{
    /// <summary>
    /// The most digits of a rate. The search ends where floating-point numbers do, which is about here.
    /// </summary>
    private const int MAX_DIGITS = 15;

    /// <summary>
    /// How many digits the bounds of a rate keep when they go into the formula for the year. Its power multiplies their number.
    /// </summary>
    private const int DIGITS_OF_BOUNDS = 25;

    /// <summary>
    /// How many digits the formula for the year is computed with.
    /// </summary>
    private const int WORKING_DIGITS = 60;

    /// <summary>
    /// Writes the rate.
    /// </summary>
    /// <param name="rate">The rate per unit of time.</param>
    /// <param name="periodsPerYear">How many periods a year has, or null when the rate counts per year already or nobody knows.</param>
    /// <returns>The rate as a fraction and as a percentage, with the number of digits which are certain in all of its numbers.</returns>
    public static JsonObject Write(InterestRate rate, int? periodsPerYear)
    {
        var low = Round(rate.Low, ERounding.Floor);
        var high = Round(rate.High, ERounding.Ceiling);
        if (rate.Exact is { } exact)
            low = high = exact.ToEDecimal(PrecisionContexts.Of(DIGITS_OF_BOUNDS));

        var digits = MathFormatting.CountMatchingDigits(low, high, MAX_DIGITS);
        if (digits is 0)
            return new()
            {
                ["at_least"] = MathFormatting.FormatDecimal(low, 1),
                ["at_most"] = MathFormatting.FormatDecimal(high, 1),
            };

        var effective = periodsPerYear is { } periods ? new[] { EffectiveRateOf(low, periods), EffectiveRateOf(high, periods) } : null;
        if (effective is not null)
            digits = Math.Min(digits, MathFormatting.CountMatchingDigits(effective[0], effective[1], MAX_DIGITS));

        var result = new JsonObject
        {
            ["rate"] = MathFormatting.FormatDecimal(high, digits),
            ["rate_percent"] = MathFormatting.FormatDecimal(high.ScaleByPowerOfTen(2), digits),
        };

        if (rate.Exact is not null)
            result["exact"] = rate.Exact.ToString();

        if (effective is not null && periodsPerYear is { } number)
        {
            result["nominal_annual_rate_percent"] = MathFormatting.FormatDecimal(high.Multiply(number).ScaleByPowerOfTen(2), digits);
            result["effective_annual_rate_percent"] = MathFormatting.FormatDecimal(effective[1].ScaleByPowerOfTen(2), digits);
        }

        result["digits"] = digits;
        return result;
    }

    /// <summary>
    /// Writes an annual percentage rate, also rounded to two decimal places of a percent as it stands in a contract.
    /// </summary>
    /// <param name="rate">The rate per year.</param>
    /// <returns>The same as Write, with the rounded percentage in front when its two decimal places are certain.</returns>
    public static JsonObject WriteAnnualPercentageRate(InterestRate rate)
    {
        var result = Write(rate, periodsPerYear: null);
        var low = RoundPercentage(rate.Exact?.ToEDecimal(PrecisionContexts.Of(DIGITS_OF_BOUNDS)) ?? rate.Low);
        var high = RoundPercentage(rate.Exact?.ToEDecimal(PrecisionContexts.Of(DIGITS_OF_BOUNDS)) ?? rate.High);
        if (low.CompareTo(high) is 0)
            result.Insert(0, "annual_percentage_rate_percent", high.ToPlainString());

        return result;
    }

    /// <summary>
    /// The law rounds a figure of 5 up, see annex III of the directive (EU) 2023/2225, part I, remark d.
    /// </summary>
    private static EDecimal RoundPercentage(EDecimal rate) => rate.ScaleByPowerOfTen(2).Quantize(-2, ERounding.HalfUp);

    private static EDecimal Round(EDecimal value, ERounding rounding) => value.RoundToPrecision(EContext.ForPrecisionAndRounding(DIGITS_OF_BOUNDS, rounding));

    private static EDecimal EffectiveRateOf(EDecimal rate, int periodsPerYear)
    {
        var values = new FormulaValues()
            .Set(InterestFormulas.NOMINAL_RATE, Entity.Number.Real.Create(rate.Multiply(periodsPerYear)))
            .Set(InterestFormulas.PERIODS_PER_YEAR, periodsPerYear);

        return NumericEvaluator.EvaluateAt(FormulaExpression.Read(InterestFormulas.EFFECTIVE_ANNUAL_RATE).With(values).Right, WORKING_DIGITS).RealPart.EDecimal;
    }
}