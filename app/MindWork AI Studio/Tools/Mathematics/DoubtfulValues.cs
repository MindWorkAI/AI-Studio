using System.Globalization;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Counts the values of one call which only hundreds of digits tell from rounding.
/// </summary>
/// <remarks>
/// Whether a number such as sin(1)^2 + cos(1)^2 - 1 is 0, or whether e^(i*pi)*sqrt(2) is real, takes 40 to 100 milliseconds,
/// while two evaluations with fewer digits settle most others within a few. A matrix may have hundreds of entries.<br/><br/>
/// Make one for each call of a tool.
/// </remarks>
public sealed class DoubtfulValues
{
    private int remaining = MathLimits.MAX_DOUBTFUL_VALUES;

    /// <summary>
    /// Whether the limit allows another value.
    /// </summary>
    public bool HasLeft => this.remaining > 0;

    /// <summary>
    /// Counts a value.
    /// </summary>
    /// <exception cref="MathComputationException">The call has more of these values than MathLimits.MAX_DOUBTFUL_VALUES.</exception>
    public void Count()
    {
        if (!this.HasLeft)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"More than {MathLimits.MAX_DOUBTFUL_VALUES} values of this computation are so close to 0, or to a real number, that only hundreds of digits tell the difference. That is the limit of the tool."));

        this.remaining--;
    }
}