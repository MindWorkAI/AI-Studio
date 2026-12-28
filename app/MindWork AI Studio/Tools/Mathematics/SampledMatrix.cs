using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The values of a square matrix at one point of its variables, as decimals.
/// </summary>
/// <remarks>
/// It computes a determinant in another way than ExactMatrices, so that the two can be compared: with decimals, and with the
/// largest entry of a column as its pivot.
/// </remarks>
public sealed class SampledMatrix
{
    private readonly EDecimal[][] realParts;

    private readonly EDecimal[][] imaginaryParts;

    private readonly EContext context;

    private SampledMatrix(EDecimal[][] realParts, EDecimal[][] imaginaryParts, EContext context)
    {
        this.realParts = realParts;
        this.imaginaryParts = imaginaryParts;
        this.context = context;
    }

    /// <summary>
    /// Evaluates the entries of a matrix.
    /// </summary>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <param name="point">The value of each variable.</param>
    /// <param name="precision">How many digits the values have.</param>
    /// <returns>The values, or null when an entry has none at this point.</returns>
    public static SampledMatrix? Of(MatrixOperand matrix, IReadOnlyDictionary<Entity.Variable, Entity> point, int precision)
    {
        var realParts = new EDecimal[matrix.RowCount][];
        var imaginaryParts = new EDecimal[matrix.RowCount][];
        for (var row = 0; row < matrix.RowCount; row++)
        {
            realParts[row] = new EDecimal[matrix.ColumnCount];
            imaginaryParts[row] = new EDecimal[matrix.ColumnCount];
            for (var column = 0; column < matrix.ColumnCount; column++)
            {
                if (ValueAt(matrix[row, column], point, precision) is not { } value)
                    return null;

                realParts[row][column] = value.RealPart.EDecimal;
                imaginaryParts[row][column] = value.ImaginaryPart.EDecimal;
            }
        }

        return new(realParts, imaginaryParts, EContext.ForPrecision(precision));
    }

    /// <summary>
    /// The value of an expression at a point.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="point">The value of each variable.</param>
    /// <param name="precision">How many digits the value has.</param>
    /// <returns>The value, or null when there is none.</returns>
    public static Entity.Number.Complex? ValueAt(Entity expression, IReadOnlyDictionary<Entity.Variable, Entity> point, int precision)
    {
        try
        {
            var substituted = NumericCheck.Substitute(expression, point);
            return substituted.EvaluableNumerical && NumericEvaluator.EvaluateAt(substituted, precision) is { } value && value.RealPart.EDecimal.IsFinite && value.ImaginaryPart.EDecimal.IsFinite ? value : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// The largest value a determinant with rows of these lengths can have, by Hadamard. Rounding is measured by it.
    /// </summary>
    /// <returns>The product of the lengths of the rows.</returns>
    public EDecimal Bound() => this.realParts.Zip(this.imaginaryParts, (real, imaginary) => real.Concat(imaginary).Aggregate(EDecimal.Zero, (sum, part) => sum.Add(part.Multiply(part, this.context), this.context)))
        .Aggregate(EDecimal.One, (product, square) => product.Multiply(square, this.context))
        .Sqrt(this.context);

    /// <summary>
    /// Computes the determinant.
    /// </summary>
    /// <returns>The determinant.</returns>
    public Entity.Number.Complex Determinant()
    {
        EDecimal[][] real = [..this.realParts.Select(row => row.ToArray())];
        EDecimal[][] imaginary = [..this.imaginaryParts.Select(row => row.ToArray())];
        var realDeterminant = EDecimal.One;
        var imaginaryDeterminant = EDecimal.Zero;
        for (var step = 0; step < real.Length; step++)
        {
            var column = step;
            var pivotRow = Enumerable.Range(step, real.Length - step).MaxBy(row => this.SquareOf(real[row][column], imaginary[row][column]));
            var square = this.SquareOf(real[pivotRow][column], imaginary[pivotRow][column]);
            if (square.IsZero)
                return Entity.Number.Integer.Zero;

            if (pivotRow != step)
            {
                (real[step], real[pivotRow]) = (real[pivotRow], real[step]);
                (imaginary[step], imaginary[pivotRow]) = (imaginary[pivotRow], imaginary[step]);
                realDeterminant = realDeterminant.Negate();
                imaginaryDeterminant = imaginaryDeterminant.Negate();
            }

            var realPivot = real[step][column];
            var imaginaryPivot = imaginary[step][column];
            for (var row = step + 1; row < real.Length; row++)
            {
                // The factor is the leading entry of the row divided by the pivot:
                var realFactor = this.RealProduct(real[row][column], imaginary[row][column], realPivot, imaginaryPivot.Negate()).Divide(square, this.context);
                var imaginaryFactor = this.ImaginaryProduct(real[row][column], imaginary[row][column], realPivot, imaginaryPivot.Negate()).Divide(square, this.context);
                for (var other = column + 1; other < real.Length; other++)
                {
                    var realStep = this.RealProduct(realFactor, imaginaryFactor, real[step][other], imaginary[step][other]);
                    var imaginaryStep = this.ImaginaryProduct(realFactor, imaginaryFactor, real[step][other], imaginary[step][other]);
                    real[row][other] = real[row][other].Subtract(realStep, this.context);
                    imaginary[row][other] = imaginary[row][other].Subtract(imaginaryStep, this.context);
                }
            }

            var product = this.RealProduct(realDeterminant, imaginaryDeterminant, realPivot, imaginaryPivot);
            imaginaryDeterminant = this.ImaginaryProduct(realDeterminant, imaginaryDeterminant, realPivot, imaginaryPivot);
            realDeterminant = product;
        }

        // Otherwise, AngouriMath takes a tiny determinant for 0:
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        return Entity.Number.Complex.Create(realDeterminant, imaginaryDeterminant);
    }

    private EDecimal SquareOf(EDecimal real, EDecimal imaginary) => real.Multiply(real, this.context).Add(imaginary.Multiply(imaginary, this.context), this.context);

    private EDecimal RealProduct(EDecimal firstReal, EDecimal firstImaginary, EDecimal secondReal, EDecimal secondImaginary) => firstReal.Multiply(secondReal, this.context).Subtract(firstImaginary.Multiply(secondImaginary, this.context), this.context);

    private EDecimal ImaginaryProduct(EDecimal firstReal, EDecimal firstImaginary, EDecimal secondReal, EDecimal secondImaginary) => firstReal.Multiply(secondImaginary, this.context).Add(firstImaginary.Multiply(secondReal, this.context), this.context);
}