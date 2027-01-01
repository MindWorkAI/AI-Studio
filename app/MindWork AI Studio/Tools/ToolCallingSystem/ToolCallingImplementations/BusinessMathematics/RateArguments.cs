using System.Globalization;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Reads the interest rates and other percentages which a model passes to a tool.
/// </summary>
/// <remarks>
/// A rate is often no number with a few digits: 6% per year are 1.06^(1/12) - 1 per month. Rounded, it would spoil the last
/// digits of every result, so a model may write the formula.<br/><br/>
/// The likeliest mistake is a percentage instead of a fraction, such as 3.5 for 3.5%. The computation would go through with
/// 350%, so no rate above 100% is taken.
/// </remarks>
internal static class RateArguments
{
    /// <summary>
    /// How many digits of a formula are computed.
    /// </summary>
    private const int DIGITS = 50;

    /// <summary>
    /// How many digits of a formula have to be certain at least, more than any result returns.
    /// </summary>
    private const int MIN_CERTAIN_DIGITS = 30;

    private const int SHOWN_DIGITS = 15;

    private const int MAX_SHOWN_LENGTH = 60;

    /// <summary>
    /// Reads a rate which the model always has to pass, see ReadOptional.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <returns>The number or the formula as the model wrote it.</returns>
    /// <exception cref="ArgumentException">The argument is missing, neither of them, or a number which is no fraction above -1 and up to 1.</exception>
    public static string ReadRequired(JsonElement arguments, string argument) => ToolArgumentReader.TryGetArgument(arguments, argument, out var value)
        ? Read(value, argument, string.Empty)
        : throw new ArgumentException($"Missing required argument '{argument}'.");

    /// <summary>
    /// Reads a rate which the model may leave out, and refuses a plain number which cannot be one.
    /// </summary>
    /// <remarks>
    /// To read a formula takes the computation service, so only Evaluate tells whether it can be read.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The number or the formula as the model wrote it, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is neither, or a number which is no fraction above -1 and up to 1.</exception>
    public static string? ReadOptional(JsonElement arguments, string argument, string whenLeftOut) => ToolArgumentReader.TryGetArgument(arguments, argument, out var value)
        ? Read(value, argument, $" Leave it out {whenLeftOut}.")
        : null;

    private static string Read(JsonElement value, string argument, string hint)
    {
        if (NumberArgumentReader.TryReadNumber(value, out var number))
            return Problem(number) is { } problem ? throw new ArgumentException($"Argument '{argument}' was {ToolArgumentReader.Echo(value)}{problem}") : number.ToString();

        if (!ToolArgumentReader.TryGetText(value, out var text) || string.IsNullOrWhiteSpace(text))
            throw new ArgumentException($"Argument '{argument}' must be a number or a formula for one, such as \"0.05\" or \"0.06/12\", but was {ToolArgumentReader.Echo(value)}.{hint}");

        if (text.Contains('%'))
            throw new ArgumentException($"Argument '{argument}' was {ToolArgumentReader.Echo(value)}, but a rate is written as a fraction without a percent sign: 3.5% is 0.035.");

        return text.Trim();
    }

    /// <summary>
    /// Computes a rate.
    /// </summary>
    /// <remarks>
    /// Call it inside a computation of MathComputationService.
    /// </remarks>
    /// <param name="text">The number or the formula, as ReadOptional returned it.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The rate, with far more digits than any result returns.</returns>
    /// <exception cref="MathComputationException">The formula cannot be read, or its value is no fraction above -1 and up to 1.</exception>
    public static EDecimal Evaluate(string text, string argument, CancellationToken token)
    {
        if (MathFormatting.TryReadDecimal(text, out var number))
            return number;

        var formula = EntryReader.Read(text, argument);
        if (MathVariables.FreeIn(formula) is { Count: > 0 } variables)
            throw new MathComputationException($"Argument '{argument}' contains the variable '{variables[0]}', but has to be a number or a formula without variables.");

        var value = NumericEvaluator.Evaluate(formula, DIGITS, token);
        var rate = value.Value.RealPart.EDecimal;
        if (!value.Value.ImaginaryPart.EDecimal.IsZero || !rate.IsFinite || (value.Digits < MIN_CERTAIN_DIGITS && !rate.IsZero))
            throw new MathComputationException($"Argument '{argument}' is '{text.Shorten(MAX_SHOWN_LENGTH)}', whose value cannot be computed as a real number with enough digits.");

        return Problem(rate) is { } problem ? throw new MathComputationException($"Argument '{argument}' is '{text.Shorten(MAX_SHOWN_LENGTH)}', i.e., {MathFormatting.FormatDecimal(rate, SHOWN_DIGITS)}{problem}") : rate;
    }

    /// <summary>
    /// A rate as a percentage, the way the language in use writes it, for the user who confirms the call. A formula stays as it is.
    /// </summary>
    /// <param name="text">The number or the formula, as ReadOptional returned it.</param>
    /// <param name="culture">The culture of the language in use.</param>
    public static string Show(string text, CultureInfo culture) => MathFormatting.TryReadDecimal(text, out var number)
        ? number.ToDecimal().ToString(culture.NumberFormat.PercentPositivePattern is 0 ? "#,##0.############ %" : "#,##0.############%", culture)
        : text;

    /// <summary>
    /// Says what is wrong with the value of a rate, as the rest of a sentence, or null when nothing is.
    /// </summary>
    private static string? Problem(EDecimal rate)
    {
        if (rate.CompareTo(EDecimal.One) > 0)
            return $", i.e., {MathFormatting.FormatDecimal(rate.ScaleByPowerOfTen(2), SHOWN_DIGITS)}%. A rate is a fraction of at most 1, which is 100%: 3.5% is 0.035.";

        return rate.Add(EDecimal.One).Sign <= 0 ? ", but a rate has to be above -1, i.e., above -100%." : null;
    }
}