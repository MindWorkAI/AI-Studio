namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A polynomial whose coefficients are numbers with many digits, together with what rounding may do to its values.
/// </summary>
public sealed class ComplexPolynomial
{
    /// <summary>
    /// The digits which the rounding of all operations together may cost.
    /// </summary>
    /// <remarks>
    /// A polynomial of degree 100 takes 200 operations, and each of them is off by a few units of the last bit at most, so three digits suffice.
    /// </remarks>
    private const int GUARD_DIGITS = 5;

    private readonly IReadOnlyList<ComplexFloat> coefficients;

    /// <summary>
    /// Creates a polynomial.
    /// </summary>
    /// <param name="coefficients">The coefficients, from the exponent 0 on. There is at least one.</param>
    /// <param name="digits">How many significant digits of each coefficient are certain, and how many the polynomial computes with.</param>
    public ComplexPolynomial(IReadOnlyList<ComplexFloat> coefficients, int digits)
    {
        this.coefficients = coefficients;
        this.Digits = digits;
        this.Bits = BitsOf(digits);
        this.Sizes = [..coefficients.Select(coefficient => coefficient.Size)];
    }

    /// <summary>
    /// The degree, provided that the last coefficient is not 0.
    /// </summary>
    public int Degree => this.coefficients.Count - 1;

    /// <summary>
    /// How many significant digits the polynomial computes with.
    /// </summary>
    public int Digits { get; }

    /// <summary>
    /// How many bits the polynomial computes with.
    /// </summary>
    public int Bits { get; }

    /// <summary>
    /// The sizes of the coefficients, see ComplexFloat.
    /// </summary>
    public IReadOnlyList<double> Sizes { get; }

    /// <summary>
    /// The derivative of the polynomial. That of a number is 0.
    /// </summary>
    public ComplexPolynomial Derivative => new(this.Degree == 0 ? [default] : [..this.coefficients.Skip(1).Select((coefficient, index) => coefficient.Times(new(index + 1, 0, 0), this.Bits))], this.Digits);

    /// <summary>
    /// The number of bits which hold a number of digits.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The bits.</returns>
    public static int BitsOf(int digits) => digits * 10 / 3 + 1;

    /// <summary>
    /// Computes a value.
    /// </summary>
    /// <param name="number">The number to put into the polynomial.</param>
    /// <returns>The value, which RoundingAt says the error of.</returns>
    public ComplexFloat ValueAt(ComplexFloat number)
    {
        var value = this.coefficients[^1];
        for (var exponent = this.Degree - 1; exponent >= 0; exponent--)
            value = value.Times(number, this.Bits).Plus(this.coefficients[exponent], this.Bits);

        return value;
    }

    /// <summary>
    /// How large the terms of the polynomial are together, which its value may be far smaller than.
    /// </summary>
    /// <param name="size">The size of the number to put into the polynomial.</param>
    /// <returns>A size which the sum of the sizes of all terms does not exceed.</returns>
    public double SizeOfTermsAt(double size)
    {
        var largest = this.Sizes[0];
        for (var exponent = 1; exponent < this.Sizes.Count; exponent++)
            largest = Math.Max(largest, this.Sizes[exponent] + exponent * size);

        return largest + Math.Log2(this.Sizes.Count);
    }

    /// <summary>
    /// How far a value may be off, since the coefficients and all operations are rounded.
    /// </summary>
    /// <param name="size">The size of the number to put into the polynomial.</param>
    /// <returns>The size of the largest error.</returns>
    public double RoundingAt(double size) => this.SizeOfTermsAt(size) - ComplexFloat.SizeOfDigits(this.Digits - GUARD_DIGITS);
}