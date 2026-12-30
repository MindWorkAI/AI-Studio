using System.Globalization;

namespace AIStudio.Tools.Mathematics.NumericalMatrices;

/// <summary>
/// Writes the numbers of a numerical computation with those digits only which are certain.
/// </summary>
public static class NumericalDecimals
{
    /// <summary>
    /// The most significant digits a decimal gets, which is as many as every floating-point number holds.
    /// </summary>
    public const int DIGITS = 15;

    /// <summary>
    /// From this number on, two digits of a number stand in scientific notation.
    /// </summary>
    private const double MAX_WRITTEN_OUT = 1e5;

    private const double LOG_OF_2 = 0.301029995663981195;

    private const string PLUS = " + ";

    private const string MINUS = " - ";

    /// <summary>
    /// Stands for a part which a decimal does not have.
    /// </summary>
    private const string NO_PART = "0";

    /// <summary>
    /// How many significant digits of a number are certain.
    /// </summary>
    /// <remarks>
    /// The last one of them is off by one at most, once the number is rounded to it. With no certain digit, the number may as well be 0.
    /// </remarks>
    /// <param name="value">The number.</param>
    /// <param name="error">How far it may be from the true one at most.</param>
    /// <returns>A number of digits from 0 to DIGITS.</returns>
    public static int CountCertainDigits(double value, double error)
    {
        if (value is 0)
            return 0;

        // The error may take up half of the last place, and rounding the other half:
        return error > 0 ? (int)Math.Clamp(ExponentOf(value) + 1 - Math.Ceiling(Math.Log10(error) + LOG_OF_2), 0, DIGITS) : DIGITS;
    }

    /// <summary>
    /// Writes a real or complex number.
    /// </summary>
    /// <param name="real">The real part.</param>
    /// <param name="imaginary">The imaginary part; 0 for a real number.</param>
    /// <param name="error">How far the number may be from the true one at most; 0 to write all digits, also when nobody knows.</param>
    /// <param name="maxDigits">The most digits of each part.</param>
    /// <returns>The decimal, such as 1.50 - 2.25i. A part without a certain digit is left out, and 0 stands for a number which has none at all.</returns>
    public static string Format(double real, double imaginary, double error, int maxDigits)
    {
        var realDigits = Math.Min(CountCertainDigits(real, error), maxDigits);
        var imaginaryDigits = Math.Min(CountCertainDigits(imaginary, error), maxDigits);
        if (imaginaryDigits is 0)
            return realDigits is 0 ? "0" : MathFormatting.FormatCertainDigits(real, realDigits);

        var imaginaryText = MathFormatting.FormatCertainDigits(Math.Abs(imaginary), imaginaryDigits) + "i";
        if (realDigits is 0)
            return imaginary < 0 ? $"-{imaginaryText}" : imaginaryText;

        return $"{MathFormatting.FormatCertainDigits(real, realDigits)}{(imaginary < 0 ? MINUS : PLUS)}{imaginaryText}";
    }

    /// <summary>
    /// Reads a real or complex decimal back, as Format and MathFormatting.FormatNumber write it.
    /// </summary>
    /// <param name="text">The decimal, e.g., 1.50 - 2.25i.</param>
    /// <param name="real">The real part; infinite when it is too large for a floating-point number.</param>
    /// <param name="imaginary">The imaginary part, which may be infinite as well; 0 for a real number.</param>
    /// <returns>False when the text is no such decimal.</returns>
    public static bool TryRead(string text, out double real, out double imaginary)
    {
        imaginary = 0;
        Split(text, out var realText, out var imaginaryText);
        return MathFormatting.TryReadDouble(realText, out real) && MathFormatting.TryReadDouble(imaginaryText, out imaginary);
    }

    /// <summary>
    /// Takes a real or complex decimal apart, as Format and MathFormatting.FormatNumber write it, without losing a digit.
    /// </summary>
    /// <remarks>
    /// Whether the parts are numbers is not checked: of a text which is no such decimal, they are anything.
    /// </remarks>
    /// <param name="text">The decimal, e.g., 1.50 - 2.25i.</param>
    /// <param name="real">The real part, e.g., 1.50.</param>
    /// <param name="imaginary">The imaginary part with its sign, e.g., -2.25; 0 for a real number.</param>
    public static void Split(string text, out string real, out string imaginary)
    {
        real = text;
        imaginary = NO_PART;
        if (!text.EndsWith('i'))
            return;

        // Only the sign between both parts stands between spaces:
        var space = text.IndexOf(' ');
        if (space < 0)
        {
            real = NO_PART;
            imaginary = text[..^1];
        }
        else if (text.AsSpan(space).StartsWith(PLUS))
        {
            real = text[..space];
            imaginary = text[(space + PLUS.Length)..^1];
        }
        else if (text.AsSpan(space).StartsWith(MINUS))
        {
            real = text[..space];
            imaginary = $"-{text[(space + MINUS.Length)..^1]}";
        }
    }

    /// <summary>
    /// How far a decimal with all of its certain digits may be from the true number at most.
    /// </summary>
    /// <param name="value">The number before it was written.</param>
    /// <param name="error">How far it may be from the true one at most.</param>
    /// <returns>The error together with what rounding adds to it.</returns>
    public static double ErrorOfDecimal(double value, double error)
    {
        var digits = CountCertainDigits(value, error);
        return error + (digits is 0 ? Math.Abs(value) : 0.5 * Math.Pow(10, ExponentOf(value) + 1 - digits));
    }

    /// <summary>
    /// Writes how far a number may be off, with two digits and never less than it is.
    /// </summary>
    /// <param name="error">The error.</param>
    public static string FormatError(double error)
    {
        var text = FormatRoughly(error);
        return double.Parse(text, CultureInfo.InvariantCulture) >= error ? text : FormatRoughly(error * 1.05);
    }

    /// <summary>
    /// Writes the least a number can be, with two digits and never more than it is.
    /// </summary>
    /// <param name="bound">The least the number can be, which is positive.</param>
    public static string FormatLowerBound(double bound)
    {
        var text = FormatRoughly(bound);
        return double.Parse(text, CultureInfo.InvariantCulture) <= bound ? text : FormatRoughly(bound * 0.95);
    }

    /// <summary>
    /// Writes a positive number with two digits, in scientific notation when many zeros would look like digits of it.
    /// </summary>
    private static string FormatRoughly(double value) => value < MAX_WRITTEN_OUT ? MathFormatting.FormatDecimal(value, 2) : MathFormatting.FormatCertainDigits(value, 2);

    /// <summary>
    /// The exponent of a number in scientific notation, e.g., 2 for 123.
    /// </summary>
    private static double ExponentOf(double value) => Math.Floor(Math.Log10(Math.Abs(value)));
}