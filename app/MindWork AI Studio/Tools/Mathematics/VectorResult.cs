using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The result of a computation with vectors, exact and with its decimals.
/// </summary>
/// <param name="Value">The exact result: a vector or a single expression.</param>
/// <param name="Text">The exact result in plain syntax.</param>
/// <param name="Latex">The exact result as LaTeX.</param>
/// <param name="Verification">How far the result was checked.</param>
public sealed record VectorResult(Entity Value, string Text, string Latex, SymbolicVerification Verification)
{
    /// <summary>
    /// Where the result holds; null when it holds everywhere, or when nothing is known about it.
    /// </summary>
    public Entity? Condition { get; init; }

    /// <summary>
    /// The exact entries of a vector; empty for a single expression.
    /// </summary>
    public IReadOnlyList<Entity> Entries { get; init; } = [];

    /// <summary>
    /// The decimals of the result, one for each entry of a vector; empty when the result has variables or no decimals.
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
    /// An angle in degrees, as a decimal; null for any other result, and for an angle without a decimal.
    /// </summary>
    public string? Degrees { get; init; }

    /// <summary>
    /// An angle in degrees as an exact number; null when it is not rational.
    /// </summary>
    public Entity.Number.Rational? ExactDegrees { get; init; }
}