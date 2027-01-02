using System.Numerics;

namespace AIStudio.Settings;

/// <summary>
/// The smallest and the largest value which a number of the settings may have.
/// </summary>
/// <remarks>
/// A number of a configuration plugin beyond them is ignored, one the user set is moved to the limit it went beyond. For
/// the bounds of a random pause, see PauseLimits.
/// </remarks>
/// <param name="Minimum">The smallest value.</param>
/// <param name="Maximum">The largest value.</param>
/// <typeparam name="TNumber">The type of the number.</typeparam>
public sealed record NumberLimits<TNumber>(TNumber Minimum, TNumber Maximum) where TNumber : struct, INumber<TNumber>
{
    /// <summary>
    /// Whether a number lies within the limits.
    /// </summary>
    /// <param name="number">The number.</param>
    public bool Allows(TNumber number) => number >= this.Minimum && number <= this.Maximum;

    /// <summary>
    /// Moves a number into the limits.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The number, or the limit it went beyond.</returns>
    public TNumber Clamp(TNumber number) => TNumber.Clamp(number, this.Minimum, this.Maximum);
}