using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A point at which two expressions have different values.
/// </summary>
/// <param name="Point">The exact value of each variable; empty for expressions without variables.</param>
/// <param name="Left">The value of the left expression there.</param>
/// <param name="Right">The value of the right expression there.</param>
public sealed record IdentityCounterexample(IReadOnlyDictionary<Entity.Variable, Entity> Point, Entity.Number.Complex Left, Entity.Number.Complex Right)
{
    /// <summary>
    /// The numbers of digits to show the values with, the first one which shows the difference counts.
    /// </summary>
    private static readonly int[] DIGITS = [15, 30, 60, 100];

    /// <summary>
    /// How many digits the values need so that a reader sees that they differ, as few as possible.
    /// </summary>
    public int Digits => DIGITS.FirstOrDefault(digits => MathFormatting.FormatNumber(this.Left, digits) != MathFormatting.FormatNumber(this.Right, digits), DIGITS[^1]);
}