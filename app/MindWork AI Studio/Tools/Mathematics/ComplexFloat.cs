using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A complex number of any size with as many bits as an operation is asked for: (Real + Imaginary * i) * 2^Exponent.
/// </summary>
/// <remarks>
/// Finding the roots of a polynomial takes many thousands of multiplications. On a Mac, one with 100 digits takes 1 microsecond here, and 19 with the
/// numbers of AngouriMath.<br/><br/>
/// Each operation cuts its result off behind the bits it is asked for, so both parts are off by less than one unit of the last bit of the larger
/// one. Sizes are binary logarithms, which are never too large or too small for a double.
/// </remarks>
/// <param name="Real">The real part, without the power of two.</param>
/// <param name="Imaginary">The imaginary part, without the power of two.</param>
/// <param name="Exponent">The exponent of the power of two which both parts share.</param>
public readonly record struct ComplexFloat(BigInteger Real, BigInteger Imaginary, int Exponent)
{
    /// <summary>
    /// How many significant digits have to be certain, which is more than anybody gets to see.
    /// </summary>
    private const int CERTAIN_DIGITS = 20;

    /// <summary>
    /// The bits which a double takes from a longer number.
    /// </summary>
    private const int BITS_OF_DOUBLE = 60;

    /// <summary>
    /// The size of the number 4.
    /// </summary>
    public const int SIZE_OF_FOUR = 2;

    /// <summary>
    /// The number 1.
    /// </summary>
    public static readonly ComplexFloat ONE = new(BigInteger.One, BigInteger.Zero, 0);

    /// <summary>
    /// Whether the number is 0.
    /// </summary>
    public bool IsZero => this.Real.IsZero && this.Imaginary.IsZero;

    /// <summary>
    /// The size of the number, i.e., the binary logarithm of its distance from 0; negative infinity for 0.
    /// </summary>
    public double Size => SumOfSizes(2 * this.SizeOf(this.Real), 2 * this.SizeOf(this.Imaginary)) / 2;

    /// <summary>
    /// Takes over a number of AngouriMath.
    /// </summary>
    /// <param name="number">The number, whose parts are finite.</param>
    /// <param name="bits">How many bits to keep.</param>
    /// <returns>The number.</returns>
    public static ComplexFloat Of(Entity.Number.Complex number, int bits)
    {
        var context = EContext.ForPrecisionAndRounding(bits, ERounding.HalfEven);
        var real = number.RealPart.EDecimal.ToEFloat(context);
        var imaginary = number.ImaginaryPart.EDecimal.ToEFloat(context);
        return new ComplexFloat(real.Mantissa.ToBigInteger(), BigInteger.Zero, real.Exponent.ToInt32Checked())
            .Plus(new(BigInteger.Zero, imaginary.Mantissa.ToBigInteger(), imaginary.Exponent.ToInt32Checked()), bits);
    }

    /// <summary>
    /// The number with a size and a direction, with the digits of a double.
    /// </summary>
    /// <param name="size">The binary logarithm of its distance from 0.</param>
    /// <param name="angle">The angle between the number and the positive real numbers.</param>
    /// <returns>The number.</returns>
    public static ComplexFloat FromPolar(double size, double angle)
    {
        var exponent = (int)Math.Floor(size);
        var number = Complex.FromPolarCoordinates(Math.Pow(2, size - exponent), angle);
        return new(new(Math.ScaleB(number.Real, BITS_OF_DOUBLE)), new(Math.ScaleB(number.Imaginary, BITS_OF_DOUBLE)), exponent - BITS_OF_DOUBLE);
    }

    /// <summary>
    /// The size of a sum of two positive numbers.
    /// </summary>
    /// <param name="first">The size of one number.</param>
    /// <param name="second">The size of the other one.</param>
    /// <returns>The size of their sum.</returns>
    public static double SumOfSizes(double first, double second)
    {
        var larger = Math.Max(first, second);
        return double.IsNegativeInfinity(larger) ? larger : larger + Math.Log2(1 + Math.Pow(2, Math.Min(first, second) - larger));
    }

    /// <summary>
    /// Adds a number.
    /// </summary>
    /// <param name="other">The other number.</param>
    /// <param name="bits">How many bits to keep.</param>
    /// <returns>The sum.</returns>
    public ComplexFloat Plus(ComplexFloat other, int bits)
    {
        if (this.IsZero)
            return other;

        if (other.IsZero)
            return this;

        var (high, low) = this.Exponent >= other.Exponent ? (this, other) : (other, this);
        var shift = high.Exponent - low.Exponent;

        // No bit of the smaller number would be kept:
        if (shift > 3 * bits)
            return high;

        return new ComplexFloat((high.Real << shift) + low.Real, (high.Imaginary << shift) + low.Imaginary, low.Exponent).CutOff(bits);
    }

    /// <summary>
    /// Subtracts a number.
    /// </summary>
    /// <param name="other">The other number.</param>
    /// <param name="bits">How many bits to keep.</param>
    /// <returns>The difference.</returns>
    public ComplexFloat Minus(ComplexFloat other, int bits) => this.Plus(new(-other.Real, -other.Imaginary, other.Exponent), bits);

    /// <summary>
    /// Multiplies with a number.
    /// </summary>
    /// <param name="other">The other number.</param>
    /// <param name="bits">How many bits to keep.</param>
    /// <returns>The product.</returns>
    public ComplexFloat Times(ComplexFloat other, int bits) => new ComplexFloat(
        this.Real * other.Real - this.Imaginary * other.Imaginary,
        this.Real * other.Imaginary + this.Imaginary * other.Real,
        this.Exponent + other.Exponent).CutOff(bits);

    /// <summary>
    /// Divides by a number.
    /// </summary>
    /// <param name="other">The other number, which is not 0.</param>
    /// <param name="bits">How many bits to keep.</param>
    /// <returns>The quotient.</returns>
    public ComplexFloat DividedBy(ComplexFloat other, int bits)
    {
        var real = this.Real * other.Real + this.Imaginary * other.Imaginary;
        var imaginary = this.Imaginary * other.Real - this.Real * other.Imaginary;
        var divisor = other.Real * other.Real + other.Imaginary * other.Imaginary;

        // The integers are divided, so the dividend needs as many bits more than the divisor as the quotient is to have:
        var shift = Math.Max(0, (int)(bits + 2 + divisor.GetBitLength() - Math.Max(real.GetBitLength(), imaginary.GetBitLength())));
        return new ComplexFloat((real << shift) / divisor, (imaginary << shift) / divisor, this.Exponent - other.Exponent - shift).CutOff(bits);
    }

    /// <summary>
    /// The number with nothing but digits which are certain.
    /// </summary>
    /// <remarks>
    /// A part which its uncertainty hides is far too small for the digits of the number to show it, and becomes 0. For the root of a polynomial
    /// with real coefficients, this is even exact: see PolynomialRootFinder.AreCertain.
    /// </remarks>
    /// <param name="uncertainty">The size of the largest distance between this number and the one it stands for; negative infinity when they are the same.</param>
    /// <returns>The number, or null when too few of its digits are certain.</returns>
    public ComplexFloat? WithCertainParts(double uncertainty)
    {
        if (double.IsNegativeInfinity(uncertainty))
            return this;

        var smallest = uncertainty + SizeOfDigits(CERTAIN_DIGITS);
        if (!(this.Size >= smallest) || !IsClear(this.SizeOf(this.Real)) || !IsClear(this.SizeOf(this.Imaginary)))
            return null;

        return this with
        {
            Real = this.SizeOf(this.Real) <= uncertainty ? BigInteger.Zero : this.Real,
            Imaginary = this.SizeOf(this.Imaginary) <= uncertainty ? BigInteger.Zero : this.Imaginary,
        };

        bool IsClear(double part) => part <= uncertainty || part >= smallest;
    }

    /// <summary>
    /// Hands the number over to AngouriMath.
    /// </summary>
    /// <param name="digits">How many significant digits to keep.</param>
    /// <returns>The number.</returns>
    public Entity.Number.Complex ToNumber(int digits)
    {
        var exponent = EInteger.FromInt32(this.Exponent);
        var context = PrecisionContexts.Of(digits);
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        return this.Imaginary.IsZero ? Entity.Number.Real.Create(PartOf(this.Real)) : Entity.Number.Complex.Create(PartOf(this.Real), PartOf(this.Imaginary));

        EDecimal PartOf(BigInteger part) => EFloat.Create(part.ToEInteger(), exponent).ToEDecimal().RoundToPrecision(context);
    }

    /// <summary>
    /// The size of a power of ten.
    /// </summary>
    /// <param name="digits">The exponent.</param>
    /// <returns>The binary logarithm of the power.</returns>
    public static double SizeOfDigits(int digits) => digits * Math.Log2(10);

    private double SizeOf(BigInteger part)
    {
        if (part.IsZero)
            return double.NegativeInfinity;

        var shift = Math.Max(0, (int)part.GetBitLength() - BITS_OF_DOUBLE);
        return Math.Log2((double)BigInteger.Abs(part >> shift)) + shift + this.Exponent;
    }

    private ComplexFloat CutOff(int bits)
    {
        var shift = (int)Math.Max(this.Real.GetBitLength(), this.Imaginary.GetBitLength()) - bits;
        return shift <= 0 ? this : new(this.Real >> shift, this.Imaginary >> shift, this.Exponent + shift);
    }
}