namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// The value of a series of payments as a function of the interest rate, with bounds for the error of every value.
/// </summary>
/// <remarks>
/// With x = ln(1 + r), a payment of a after the time t is worth a * e^(-t * x). Every term falls when x grows, and the one at
/// the time 0 stays. For rates below 0, the same series is counted from its end, so its terms fall when -x grows, and
/// nothing overflows. Both cases are this class: the exponent is the size of x, and the time of a payment its distance from
/// the first or the last one.
/// </remarks>
internal sealed class DiscountedSeries
{
    /// <summary>
    /// The distance between 1 and the next floating-point number.
    /// </summary>
    private const double UNIT = 1.0 / (1L << 52);

    /// <summary>
    /// More than all terms together can lose which are too small for a floating-point number, and far less than any payment.
    /// </summary>
    private const double TINY = 1e-290;

    private readonly double[] amounts;

    private readonly double[] times;

    private readonly double total;

    /// <summary>
    /// Creates the series.
    /// </summary>
    /// <param name="amounts">The payments, none of them 0.</param>
    /// <param name="times">When each of them is paid, 0 or more, the one with 0 first.</param>
    /// <param name="total">The sum of all payments, which is the value at the exponent 0.</param>
    public DiscountedSeries(double[] amounts, double[] times, decimal total)
    {
        this.amounts = amounts;
        this.times = times;
        this.total = (double)total;
        this.Duration = times.Max();
    }

    /// <summary>
    /// The largest time of a payment.
    /// </summary>
    public double Duration { get; }

    public int Count => this.amounts.Length;

    /// <summary>
    /// Whether the payment at the time 0 outweighs all others together. It then does so at every larger exponent as well.
    /// </summary>
    /// <param name="point">The point.</param>
    public bool IsSettledFrom(DiscountedPoint point)
    {
        var first = Math.Abs(this.amounts[0]);
        return point.Received.High + point.Paid.High < first * 2 * (1 - 4 * UNIT);
    }

    /// <summary>
    /// The value of the series.
    /// </summary>
    /// <param name="exponent">The size of ln(1 + r).</param>
    public DiscountedPoint At(double exponent)
    {
        var received = new ErrorSum();
        var paid = new ErrorSum();
        var receivedSlope = new ErrorSum();
        var paidSlope = new ErrorSum();
        for (var index = 0; index < this.amounts.Length; index++)
        {
            var time = this.times[index];
            var power = time * exponent;
            var term = this.amounts[index] * Math.Exp(-power);

            // The amount, the time, the two products, and the exponential function are off by less than one unit each, and an error of
            // the power counts as often as the power is large:
            var error = (power + 4) * UNIT;
            if (term >= 0)
            {
                received.Add(term, error);
                receivedSlope.Add(time * term, error + 2 * UNIT);
            }
            else
            {
                paid.Add(-term, error);
                paidSlope.Add(-time * term, error + 2 * UNIT);
            }
        }

        // The sum of the payments is known without any error:
        var value = exponent is 0 ? new(this.total, this.total) : received.Bounds - paid.Bounds;
        return new(exponent, received.Bounds, paid.Bounds, receivedSlope.Bounds, paidSlope.Bounds, value);
    }

    /// <summary>
    /// Adds numbers from 0 on, together with bounds for their errors.
    /// </summary>
    /// <remarks>
    /// It carries what each addition rounds away, as W. Kahan described, so the error of the sum does not grow with the number of its terms.
    /// </remarks>
    private struct ErrorSum
    {
        private double sum;

        private double carry;

        private double error;

        public readonly Bounds Bounds
        {
            get
            {
                // Covers the rounding of this sum and of the one of the errors as well:
                var margin = this.error * (1 + 1e-9) + 4 * UNIT * this.sum + TINY;
                return new(Math.Max(0, this.sum - margin), this.sum + margin);
            }
        }

        public void Add(double term, double relativeError)
        {
            var corrected = term - this.carry;
            var next = this.sum + corrected;
            this.carry = next - this.sum - corrected;
            this.sum = next;
            this.error += term * relativeError;
        }
    }
}