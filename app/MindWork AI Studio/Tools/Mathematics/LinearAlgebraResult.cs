using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The result of a computation with vectors or matrices, exact and with its decimals.
/// </summary>
/// <param name="Shape">Whether the result is a number, a vector, or a matrix.</param>
/// <param name="Text">The exact result in plain syntax; null for a matrix which is too long to be written as a whole, and when there is no value.</param>
/// <param name="Latex">The exact result as LaTeX; null in the same cases, each for its own length.</param>
/// <param name="Verification">How far the result was checked.</param>
public sealed record LinearAlgebraResult(LinearAlgebraShape Shape, string? Text, string? Latex, SymbolicVerification Verification)
{
    /// <summary>
    /// Where the result holds; null when it holds everywhere, or when nothing is known about it.
    /// </summary>
    public Entity? Condition { get; init; }

    /// <summary>
    /// The exact entries of a vector, or those of a matrix, row by row; empty for a single expression.
    /// </summary>
    public IReadOnlyList<Entity> Entries { get; init; } = [];

    /// <summary>
    /// The number of columns of a matrix; 1 for a vector.
    /// </summary>
    public int ColumnCount { get; init; } = 1;

    /// <summary>
    /// The decimals of the result, one for each of its entries; empty when the result has variables or no decimals.
    /// </summary>
    public IReadOnlyList<string> Decimals { get; init; } = [];

    /// <summary>
    /// The same decimals with MathLimits.ROUNDED_DIGITS significant digits at most.
    /// </summary>
    /// <remarks>
    /// Rounded from the values, not from Decimals: rounding twice may give another last digit.
    /// </remarks>
    public IReadOnlyList<string> RoundedDecimals { get; init; } = [];

    /// <summary>
    /// How many significant digits every decimal has for certain.
    /// </summary>
    public int Digits { get; init; }

    /// <summary>
    /// The pivot columns of an echelon form, counted from 1; null for any other result.
    /// </summary>
    public IReadOnlyList<int>? PivotColumns { get; init; }

    /// <summary>
    /// How many vectors span the null space of a matrix, which are the columns of the result; null for any other result.
    /// </summary>
    public int? Dimension { get; init; }

    /// <summary>
    /// How many solutions a system of equations has; null for any other result.
    /// </summary>
    public SolutionCount? Solutions { get; init; }

    /// <summary>
    /// The variables in the solution of a system which may have any value; null for any other result.
    /// </summary>
    public IReadOnlyList<string>? FreeParameters { get; init; }

    /// <summary>
    /// The variable of a characteristic polynomial, or of the polynomials among the eigenvalues, which no entry of the matrix uses; null without any polynomial.
    /// </summary>
    public string? PolynomialVariable { get; init; }

    /// <summary>
    /// The different eigenvalues of a matrix; null for any other result.
    /// </summary>
    public IReadOnlyList<Eigenvalue>? Eigenvalues { get; init; }

    /// <summary>
    /// Whether each eigenvalue has a value or at least its decimals; null for any other result.
    /// </summary>
    public bool? IsComplete { get; init; }

    /// <summary>
    /// Whether a matrix has as many independent eigenvectors as rows, over the complex numbers; null for any other result.
    /// </summary>
    public bool? IsDiagonalizable { get; init; }

    /// <summary>
    /// An angle in degrees, as a decimal; null for any other result, and for an angle without a decimal.
    /// </summary>
    public string? Degrees { get; init; }

    /// <summary>
    /// An angle in degrees as an exact number; null when it is not rational.
    /// </summary>
    public Entity.Number.Rational? ExactDegrees { get; init; }
}