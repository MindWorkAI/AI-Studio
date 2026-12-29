using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Gives the decimals of an exact result, both in full and rounded.
/// </summary>
/// <remarks>
/// Both come from the same value: rounding a decimal which is rounded already may give another last digit.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
/// <param name="issues">The issues of the result, which say what is uncertain about a decimal.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class ResultDecimals(DoubtfulValues doubtfulValues, List<string> issues, CancellationToken token)
{
    /// <summary>
    /// How many significant digits a decimal has: as many as a double, since the numeric methods for matrices carry no more either.
    /// </summary>
    public const int DIGITS = 15;

    /// <summary>
    /// How many values with an uncertain decimal the issues name. A large matrix may have hundreds of them, all for the same reason.
    /// </summary>
    private const int MAX_NAMED_VALUES = 3;

    /// <summary>
    /// The decimals of several values.
    /// </summary>
    /// <param name="values">The values, without variables.</param>
    /// <param name="nameOf">What an issue calls the value at a position, counted from 0, e.g., Entry 3; null for a single value, which needs no name.</param>
    /// <returns>The decimals; none at all when too many of the values take many digits, which the issues say.</returns>
    /// <exception cref="MathComputationException">A value is no number.</exception>
    public DecimalTexts Of(IReadOnlyList<Entity> values, Func<int, string>? nameOf = null)
    {
        if (this.Evaluate(values) is not { } numbers)
        {
            issues.Add($"The result comes without decimals, since more than {MathLimits.MAX_DOUBTFUL_VALUES} values of this computation are so close to 0, or to a real number, that only hundreds of digits tell the difference.");
            return new([], [], 0);
        }

        var texts = new List<string>(values.Count);
        var roundedTexts = new List<string>(values.Count);
        var digits = DIGITS;
        var uncertain = 0;
        for (var index = 0; index < values.Count; index++)
        {
            var position = index;
            var number = numbers[values[position]];
            texts.Add(MathFormatting.FormatNumber(number.Value, Math.Max(number.Digits, 1)));
            roundedTexts.Add(MathFormatting.FormatNumber(number.Value, Math.Clamp(number.Digits, 1, MathLimits.ROUNDED_DIGITS)));
            digits = Math.Min(digits, number.Digits);
            if (number.Issues.Count > 0 && ++uncertain <= MAX_NAMED_VALUES)
                issues.AddRange(number.Issues.Select(issue => nameOf is null ? issue : $"{nameOf(position)}: {issue}"));
        }

        if (uncertain > MAX_NAMED_VALUES)
            issues.Add($"There is something uncertain about {uncertain - MAX_NAMED_VALUES} more of the decimals.");

        return new(texts, roundedTexts, digits);
    }

    /// <summary>
    /// Whether a decimal tells anything new about a value without variables: not for a whole number, nor for one such as 2 - i.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>True for any other number.</returns>
    public static bool TellsMoreThan(Entity value) => !NumericEvaluator.IsExactArithmetic(value) || NumericEvaluator.ExactValueOf(value) is not { RealPart: Entity.Number.Integer, ImaginaryPart: Entity.Number.Integer };

    /// <summary>
    /// Evaluates each different value once, or returns null when too many of them take many digits.
    /// </summary>
    private Dictionary<Entity, NumericValue>? Evaluate(IReadOnlyList<Entity> values)
    {
        // A single value may take as many digits as it needs:
        if (values.Count == 1)
            return new() { [values[0]] = NumericEvaluator.Evaluate(values[0], DIGITS, token) };

        var numbers = new Dictionary<Entity, NumericValue>();
        try
        {
            foreach (var value in values)
                if (!numbers.ContainsKey(value))
                    numbers.Add(value, NumericEvaluator.Evaluate(value, DIGITS, doubtfulValues, token));
        }
        catch (MathComputationException) when (!doubtfulValues.HasLeft)
        {
            return null;
        }

        return numbers;
    }
}