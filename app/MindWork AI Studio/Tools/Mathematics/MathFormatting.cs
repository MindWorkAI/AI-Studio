using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Writes the results of the Mathematics tools for the model: as text, as LaTeX, and as decimals.
/// </summary>
/// <remarks>
/// Every number is written the same way whatever the language of the user, because it goes to a
/// model and comes back in the plain syntax of the tools.
/// </remarks>
public static partial class MathFormatting
{
    /// <summary>
    /// The longest text TryReadDecimal reads: MathLimits.MAX_DIGITS digits, written out with the zeros around them.
    /// </summary>
    private const int MAX_DECIMAL_LENGTH = 200;

    /// <summary>
    /// The smallest decimal exponent written without scientific notation.
    /// </summary>
    private const int MIN_PLAIN_EXPONENT = -6;

    /// <summary>
    /// The largest decimal exponent written without scientific notation.
    /// </summary>
    private const int MAX_PLAIN_EXPONENT = 20;

    /// <summary>
    /// An expression in the plain syntax which the tools also read.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="what">What the expression is, named when it is too long.</param>
    /// <returns>The expression as text.</returns>
    /// <exception cref="MathComputationException">The text is longer than MathLimits.MAX_RESULT_LENGTH.</exception>
    public static string ToText(Entity expression, string what) => EnsureLength(expression.Stringize(), what);

    /// <summary>
    /// An expression as LaTeX, which the chat renders.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="what">What the expression is, named when it is too long.</param>
    /// <returns>The expression as LaTeX.</returns>
    /// <exception cref="MathComputationException">The LaTeX is longer than MathLimits.MAX_RESULT_LENGTH.</exception>
    public static string ToLatex(Entity expression, string what) => EnsureLength(expression.Latexize(), what);

    /// <summary>
    /// A list in the plain syntax of the tools, such as [1, 2]. A list of lists is a matrix.
    /// </summary>
    /// <param name="entries">The texts of the entries.</param>
    /// <returns>The list as text.</returns>
    public static string ToListText(IEnumerable<string> entries) => $"[{string.Join(", ", entries)}]";

    /// <summary>
    /// A matrix as LaTeX. AngouriMath writes a matrix with a single column like a vector, so the rows come one by one.
    /// </summary>
    /// <param name="rows">The LaTeX of the entries, row by row.</param>
    /// <returns>The matrix as LaTeX.</returns>
    public static string ToMatrixLatex(IEnumerable<IEnumerable<string>> rows) => $@"\begin{{bmatrix}}{string.Join(@" \\ ", rows.Select(row => string.Join(" & ", row)))}\end{{bmatrix}}";

    /// <summary>
    /// Refuses a text longer than MathLimits.MAX_RESULT_LENGTH.
    /// </summary>
    /// <param name="text">The text of a result.</param>
    /// <param name="what">What the text is, named when it is too long.</param>
    /// <returns>The text.</returns>
    /// <exception cref="MathComputationException">The text is too long.</exception>
    public static string EnsureLength(string text, string what)
    {
        if (text.Length > MathLimits.MAX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"{what} has {text.Length:N0} characters, but at most {MathLimits.MAX_RESULT_LENGTH:N0} are returned."));

        return text;
    }

    /// <summary>
    /// A decimal, rounded to the given number of significant digits.
    /// </summary>
    /// <remarks>
    /// Trailing zeros are left out, so 0.5 stays 0.5 at twenty digits; how many digits the value
    /// carries is reported next to it. Between 1e-6 and 1e21 the decimal is written out, beyond that
    /// in scientific notation such as 6.02214076e+23.
    /// </remarks>
    /// <param name="value">The value.</param>
    /// <param name="digits">How many significant digits to keep.</param>
    /// <returns>The decimal.</returns>
    public static string FormatDecimal(EDecimal value, int digits)
    {
        if (value.IsNaN())
            return "NaN";

        if (value.IsInfinity())
            return value.IsNegative ? "-oo" : "+oo";

        var rounded = value.RoundToPrecision(EContext.ForPrecisionAndRounding(digits, ERounding.HalfEven)).Reduce(null);
        if (rounded.IsZero)
            return "0";

        var mantissa = rounded.Mantissa.Abs().ToString();
        var exponent = rounded.Exponent.ToInt64Checked() + mantissa.Length - 1;
        if (exponent is >= MIN_PLAIN_EXPONENT and <= MAX_PLAIN_EXPONENT)
            return rounded.ToPlainString();

        var scientific = new StringBuilder();
        if (rounded.IsNegative)
            scientific.Append('-');

        scientific.Append(mantissa[0]);
        if (mantissa.Length > 1)
            scientific.Append('.').Append(mantissa, 1, mantissa.Length - 1);

        scientific.Append('e').Append(exponent < 0 ? '-' : '+').Append(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture));
        return scientific.ToString();
    }

    /// <summary>
    /// Reads a decimal back, as FormatDecimal writes it, or as a model does.
    /// </summary>
    /// <remarks>
    /// Takes a real, finite number only, and nothing which had to be computed, such as a fraction.
    /// </remarks>
    /// <param name="text">The text, e.g., -1.5 or 6.02214076e+23.</param>
    /// <param name="value">The number; null when the method returns false.</param>
    /// <returns>False when the text is no such number.</returns>
    public static bool TryReadDecimal(string? text, [NotNullWhen(true)] out EDecimal? value)
    {
        value = text is { Length: <= MAX_DECIMAL_LENGTH } && DecimalRegex().IsMatch(text) ? EDecimal.FromString(text) : null;
        return value is not null;
    }

    /// <summary>
    /// Reads a decimal as TryReadDecimal does, but as the closest floating-point number, which is much faster.
    /// </summary>
    /// <param name="text">The text, e.g., -1.5 or 6.02214076e+23.</param>
    /// <param name="value">The number; infinite when it is too large for a floating-point number.</param>
    /// <returns>False when the text is no decimal.</returns>
    public static bool TryReadDouble(string text, out double value)
    {
        value = 0;
        return text.Length <= MAX_DECIMAL_LENGTH && DecimalRegex().IsMatch(text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    [GeneratedRegex(@"\A[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)([eE][+-]?[0-9]{1,9})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalRegex();

    /// <summary>
    /// A double, rounded to the given number of significant digits.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="digits">How many significant digits to keep, 17 at most.</param>
    /// <returns>The decimal.</returns>
    public static string FormatDecimal(double value, int digits)
    {
        if (double.IsNaN(value))
            return "NaN";

        if (double.IsInfinity(value))
            return value < 0 ? "-oo" : "+oo";

        return FormatDecimal(EDecimal.FromDouble(value), Math.Min(digits, 17));
    }

    /// <summary>
    /// A double with exactly as many significant digits as are certain, zeros at the end included, so that the decimal says how precise it is.
    /// </summary>
    /// <remarks>
    /// Written for the millions of entries a matrix may have, so it takes no arithmetic with many digits.
    /// </remarks>
    /// <param name="value">The value, a finite number other than 0.</param>
    /// <param name="digits">How many significant digits are certain, from 1 to 17.</param>
    /// <returns>The decimal. One with more digits before its point than are certain has an exponent, such as 1.23e+5.</returns>
    public static string FormatCertainDigits(double value, int digits)
    {
        // Such as -1.2345E+006:
        var text = value.ToString(string.Create(CultureInfo.InvariantCulture, $"E{digits - 1}"), CultureInfo.InvariantCulture);
        var end = text.IndexOf('E');
        var exponent = int.Parse(text.AsSpan(end + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (exponent < MIN_PLAIN_EXPONENT || exponent >= digits)
            return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, end)}e{(exponent < 0 ? '-' : '+')}{Math.Abs(exponent)}");

        var sign = value < 0 ? "-" : string.Empty;
        var mantissa = text[sign.Length..end].Replace(".", string.Empty, StringComparison.Ordinal);
        if (exponent < 0)
            return $"{sign}0.{new string('0', -exponent - 1)}{mantissa}";

        return exponent == digits - 1 ? $"{sign}{mantissa}" : $"{sign}{mantissa.AsSpan(0, exponent + 1)}.{mantissa.AsSpan(exponent + 1)}";
    }

    /// <summary>
    /// A real or complex number, rounded to the given number of significant digits, as in 1.5 - 2i.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="digits">How many significant digits to keep in each part.</param>
    /// <returns>The decimal.</returns>
    public static string FormatNumber(Entity.Number.Complex value, int digits)
    {
        var real = value.RealPart.EDecimal;
        var imaginary = value.ImaginaryPart.EDecimal;
        if (imaginary.IsZero)
            return FormatDecimal(real, digits);

        var imaginaryText = FormatDecimal(imaginary.Abs(), digits) + "i";
        if (real.IsZero)
            return imaginary.IsNegative ? "-" + imaginaryText : imaginaryText;

        return $"{FormatDecimal(real, digits)} {(imaginary.IsNegative ? '-' : '+')} {imaginaryText}";
    }

    /// <summary>
    /// How far apart two numbers lie, as the sum of the distances of their parts.
    /// </summary>
    /// <param name="first">One number.</param>
    /// <param name="second">The other number.</param>
    /// <returns>The distance, as a double.</returns>
    public static double Distance(Entity.Number.Complex first, Entity.Number.Complex second)
    {
        var context = EContext.ForPrecision(20);
        var real = first.RealPart.EDecimal.Subtract(second.RealPart.EDecimal, context).Abs();
        var imaginary = first.ImaginaryPart.EDecimal.Subtract(second.ImaginaryPart.EDecimal, context).Abs();
        return real.Add(imaginary, context).ToDouble();
    }

    /// <summary>
    /// How many significant digits two real or complex values of the same quantity have in common,
    /// measured against the larger of them, so a tiny imaginary part does not count for more than it is.
    /// </summary>
    /// <param name="first">One value.</param>
    /// <param name="second">The other value.</param>
    /// <param name="maximum">The most digits to report, for values which are equal.</param>
    /// <returns>The number of digits, between 0 and maximum.</returns>
    public static int CountMatchingDigits(Entity.Number.Complex first, Entity.Number.Complex second, int maximum)
    {
        if (first.ImaginaryPart.EDecimal.IsZero && second.ImaginaryPart.EDecimal.IsZero)
            return CountMatchingDigits(first.RealPart.EDecimal, second.RealPart.EDecimal, maximum);

        var context = EContext.ForPrecision(20);
        var firstSize = first.RealPart.EDecimal.Abs().Add(first.ImaginaryPart.EDecimal.Abs(), context);
        var secondSize = second.RealPart.EDecimal.Abs().Add(second.ImaginaryPart.EDecimal.Abs(), context);
        var scale = EDecimal.Max(firstSize, secondSize);
        var distance = NumericCheck.DistanceBetween(first, second, context);
        if (!distance.IsFinite || !scale.IsFinite)
            return 0;

        if (distance.IsZero)
            return maximum;

        // As doubles, two values below about 1e-308 would both be 0, and so agree in every digit:
        return (int)Math.Clamp(Math.Floor(-Math.Log10(distance.Divide(scale, context).ToDouble())), 0, maximum);
    }

    /// <summary>
    /// How many significant digits two values of the same quantity have in common.
    /// </summary>
    /// <remarks>
    /// Counted from their relative difference, as is usual for correct digits: 0.99999 and 1.00001
    /// agree to four digits although no digit is the same. Evaluated at two working precisions, the
    /// digits they share are the ones the computation carries.
    /// </remarks>
    /// <param name="first">One value.</param>
    /// <param name="second">The other value.</param>
    /// <param name="maximum">The most digits to report, for values which are equal.</param>
    /// <returns>The number of digits, between 0 and maximum.</returns>
    public static int CountMatchingDigits(EDecimal first, EDecimal second, int maximum)
    {
        if (first.IsNaN() || second.IsNaN() || first.IsInfinity() || second.IsInfinity())
            return 0;

        if (first.CompareTo(second) == 0)
            return maximum;

        var context = EContext.ForPrecision(20);
        var scale = first.Abs().CompareTo(second.Abs()) >= 0 ? first.Abs() : second.Abs();
        var relative = first.Subtract(second, context).Abs().Divide(scale, context).ToDouble();
        if (relative <= 0)
            return maximum;

        return (int)Math.Clamp(Math.Floor(-Math.Log10(relative)), 0, maximum);
    }
}