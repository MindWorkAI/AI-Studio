using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// A computed number together with how far off it may be.
/// </summary>
/// <param name="Value">The number.</param>
/// <param name="Error">How far the true value may lie from it at most, 0 or more.</param>
public sealed record CertainNumber(EDecimal Value, EDecimal Error)
{
    /// <summary>
    /// The sign of the true value: 1 or -1, or 0 when it is not certain.
    /// </summary>
    public int Sign => this.Value.Abs().CompareTo(this.Error) > 0 ? this.Value.Sign : 0;

    /// <summary>
    /// How many significant digits are certain.
    /// </summary>
    /// <param name="maximum">The most digits to report.</param>
    /// <returns>The number of digits, between 0 and the maximum.</returns>
    public int CountDigits(int maximum) => this.Sign is 0 ? 0 : MathFormatting.CountMatchingDigits(this.Value.Subtract(this.Error), this.Value.Add(this.Error), maximum);
}