using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Gives the decimals of an exact result, both in full and rounded.
/// </summary>
/// <remarks>
/// Both come from the same value: rounding a decimal which is rounded already may give another last digit.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="issues">The issues of the result, which say what is uncertain about a decimal.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class ResultDecimals(List<string> issues, CancellationToken token)
{
    /// <summary>
    /// How many significant digits a decimal has: as many as a double, since the numeric methods for matrices carry no more either.
    /// </summary>
    public const int DIGITS = 15;

    /// <summary>
    /// The decimals of several values.
    /// </summary>
    /// <param name="values">The values, without variables.</param>
    /// <param name="nameOf">What an issue calls the value at a position, counted from 0, e.g., Entry 3; null for a single value, which needs no name.</param>
    /// <returns>The decimals.</returns>
    /// <exception cref="MathComputationException">A value is no number.</exception>
    public DecimalTexts Of(IReadOnlyList<Entity> values, Func<int, string>? nameOf = null)
    {
        var texts = new List<string>(values.Count);
        var roundedTexts = new List<string>(values.Count);
        var digits = DIGITS;
        for (var index = 0; index < values.Count; index++)
        {
            var position = index;
            var number = NumericEvaluator.Evaluate(values[position], DIGITS, token);
            texts.Add(MathFormatting.FormatNumber(number.Value, Math.Max(number.Digits, 1)));
            roundedTexts.Add(MathFormatting.FormatNumber(number.Value, Math.Clamp(number.Digits, 1, MathLimits.ROUNDED_DIGITS)));
            digits = Math.Min(digits, number.Digits);
            issues.AddRange(number.Issues.Select(issue => nameOf is null ? issue : $"{nameOf(position)}: {issue}"));
        }

        return new(texts, roundedTexts, digits);
    }
}