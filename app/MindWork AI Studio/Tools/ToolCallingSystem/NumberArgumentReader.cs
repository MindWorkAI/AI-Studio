using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Reads amounts of money and other plain numbers which a model passes to a tool, and refuses anything else.
/// </summary>
/// <remarks>
/// The schema asks for numbers of JSON. Some models put them in quotes all the same, which says the same, so that counts as
/// well. A floating-point number would lose the last digits of an amount, so they are read from the text of the JSON.
/// </remarks>
internal static class NumberArgumentReader
{
    private const string AMOUNTS_EXPECTATION = "a list of plain numbers, such as [-10000, 1432.86]";

    private const string AMOUNT_EXPECTATION = "a plain number such as -1432.86";

    /// <summary>
    /// The largest power of ten a number may have, above and below 1. Nothing which a tool takes comes near it.
    /// </summary>
    private const int MAX_EXPONENT = 300;

    private static readonly string AMOUNT_LIMITS = string.Create(CultureInfo.InvariantCulture, $"but an amount is at most 10^{MathLimits.MAX_AMOUNT_EXPONENT} and has at most {MathLimits.MAX_AMOUNT_DECIMALS} decimal places.");

    private static readonly EDecimal LARGEST_AMOUNT = EDecimal.Create(1, MathLimits.MAX_AMOUNT_EXPONENT);

    /// <summary>
    /// Reads a list of amounts of money which the model always has to pass.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <returns>The amounts in the order the model named them, with all of their digits; there may be none.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no list, or holds anything but numbers within the limits of MathLimits.</exception>
    public static IReadOnlyList<EDecimal> ReadRequiredAmounts(JsonElement arguments, string argument) =>
        [..ToolArgumentReader.ReadRequiredValues(arguments, argument, AMOUNTS_EXPECTATION).Select((value, index) => ReadAmount(value, argument, index))];

    /// <summary>
    /// Reads an amount of money which the model always has to pass.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <returns>The amount with all of its digits.</returns>
    /// <exception cref="ArgumentException">The argument is missing, or anything but a number within the limits of MathLimits.</exception>
    public static EDecimal ReadRequiredAmount(JsonElement arguments, string argument) => ToolArgumentReader.TryGetArgument(arguments, argument, out var value)
        ? ReadAmount(value, argument, string.Empty)
        : throw new ArgumentException($"Missing required argument '{argument}'.");

    /// <summary>
    /// Reads an amount of money which the model may leave out.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The amount with all of its digits, or null when the model left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is anything but a number within the limits of MathLimits.</exception>
    public static EDecimal? ReadOptionalAmount(JsonElement arguments, string argument, string whenLeftOut) => ToolArgumentReader.TryGetArgument(arguments, argument, out var value)
        ? ReadAmount(value, argument, $" Leave it out {whenLeftOut}.")
        : null;

    private static EDecimal ReadAmount(JsonElement value, string argument, string hint)
    {
        if (!TryReadNumber(value, out var number))
            throw new ArgumentException($"Argument '{argument}' must be {AMOUNT_EXPECTATION}, but was {ToolArgumentReader.Echo(value)}.{hint}");

        return IsWithinLimits(number) ? number : throw new ArgumentException($"Argument '{argument}' was {ToolArgumentReader.Echo(value)}, {AMOUNT_LIMITS}");
    }

    /// <summary>
    /// Reads a list of whole numbers from 1 on which the model may leave out, such as how often something happens.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="maximum">The largest number.</param>
    /// <param name="whenLeftOut">What happens without the argument, completing "Leave it out ...".</param>
    /// <returns>The numbers in the order the model named them, which may be none, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but such numbers.</exception>
    public static IReadOnlyList<int>? ReadOptionalCounts(JsonElement arguments, string argument, int maximum, string whenLeftOut) =>
        ToolArgumentReader.ReadOptionalValues(arguments, argument, whenLeftOut, "a list of whole numbers, such as [1, 240]") is { } values ? [..values.Select((value, index) => ReadCount(value, argument, index, maximum))] : null;

    private static EDecimal ReadAmount(JsonElement value, string argument, int index)
    {
        if (!TryReadNumber(value, out var number))
            throw new ArgumentException($"Every value of argument '{argument}' must be {AMOUNT_EXPECTATION}, but value {index + 1} was {ToolArgumentReader.Echo(value)}.");

        return IsWithinLimits(number) ? number : throw new ArgumentException($"Value {index + 1} of argument '{argument}' was {ToolArgumentReader.Echo(value)}, {AMOUNT_LIMITS}");
    }

    private static bool IsWithinLimits(EDecimal amount) => amount.Exponent.CompareTo(-MathLimits.MAX_AMOUNT_DECIMALS) >= 0 && amount.Abs().CompareTo(LARGEST_AMOUNT) <= 0;

    private static int ReadCount(JsonElement value, string argument, int index, int maximum) => TryReadNumber(value, out var number) && number.IsInteger() && number.Sign > 0 && number.CompareTo(maximum) <= 0
        ? number.ToInt32Checked()
        : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Every value of argument '{argument}' must be a whole number from 1 to {maximum}, but value {index + 1} was {ToolArgumentReader.Echo(value)}."));

    /// <summary>
    /// Reads a number, which may stand in quotes.
    /// </summary>
    /// <param name="value">The value, as the model passed it.</param>
    /// <param name="number">The number without zeros at its end; null when the method returns false.</param>
    /// <returns>False for anything else, such as a formula, and for a number which would take gigabytes once it is written out, such as 1e999999999.</returns>
    public static bool TryReadNumber(JsonElement value, [NotNullWhen(true)] out EDecimal? number)
    {
        var text = value.ValueKind is JsonValueKind.Number ? value.GetRawText() : ToolArgumentReader.TryGetText(value, out var quoted) ? quoted.Trim() : null;
        if (!MathFormatting.TryReadDecimal(text, out number))
            return false;

        number = number.IsZero ? EDecimal.Zero : number.Reduce(null);
        return number.Exponent.Abs().CompareTo(MAX_EXPONENT) <= 0;
    }
}