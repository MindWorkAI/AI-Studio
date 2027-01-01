namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Two floating-point numbers between which a value lies for certain.
/// </summary>
/// <param name="Low">A number which is not above the value.</param>
/// <param name="High">A number which is not below the value.</param>
public readonly record struct Bounds(double Low, double High)
{
    /// <summary>
    /// The sign of the value: 1 or -1, or 0 when it is not certain or when the value is 0.
    /// </summary>
    public int Sign => this.Low > 0 ? 1 : this.High < 0 ? -1 : 0;

    /// <summary>
    /// How far from 0 the value lies at least.
    /// </summary>
    public double SmallestSize => this.Sign switch
    {
        1 => this.Low,
        -1 => -this.High,
        _ => 0,
    };

    /// <summary>
    /// How far from 0 the value lies at most.
    /// </summary>
    public double LargestSize => Math.Max(Math.Abs(this.Low), Math.Abs(this.High));

    /// <summary>
    /// Subtracts two values. The result is rounded away from the value on both sides.
    /// </summary>
    public static Bounds operator -(Bounds first, Bounds second) => new(Math.BitDecrement(first.Low - second.High), Math.BitIncrement(first.High - second.Low));
}