using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Finds all interest rates above -100% at which a series of payments is worth nothing, such as the internal rates of return of an investment.
/// </summary>
/// <remarks>
/// A method which starts at a guess, as spreadsheet programs use it, finds one rate at best and never says that there are
/// others. This one divides the whole range instead: bounds for the value of the series within a piece show that the piece
/// holds no rate, and bounds for its slope that it holds one at most, which is then closed in on. What remains are places
/// where the value touches 0, or nearly so. There, a simple fraction may be proved to be the rate; otherwise, the result
/// says that nobody can tell.<br/><br/>
/// The payments may lie any time apart, so it also works for dates, where the equation is no polynomial. Make one for each
/// search.
/// </remarks>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class InterestRateSearch(CancellationToken token)
{
    /// <summary>
    /// The smallest piece, measured against how fast the value of a series can change at all. Within less, rounding hides what happens.
    /// </summary>
    private const double SMALLEST_PIECE = 1e-8;

    /// <summary>
    /// The smallest piece, measured against its distance from 0, which leaves enough floating-point numbers to divide it further.
    /// </summary>
    private const double SMALLEST_RELATIVE_PIECE = 1e-13;

    /// <summary>
    /// How large the gap between two doubtful pieces may be which count as one place.
    /// </summary>
    private const double LARGEST_GAP = 1e-6;

    /// <summary>
    /// How many doubtful places the result names.
    /// </summary>
    private const int MAX_DOUBTFUL_PLACES = 10;

    /// <summary>
    /// How far apart two rates are at least for the user to care about both: a ten-thousandth of a percentage point.
    /// </summary>
    private static readonly EDecimal SMALLEST_DISTANCE = EDecimal.FromString("0.000001");

    /// <summary>
    /// How many digits the step from the logarithm back to the rate carries, far more than the logarithm has.
    /// </summary>
    private const int DIGITS = 50;

    /// <summary>
    /// How many payments were discounted so far, over all rates which were tried.
    /// </summary>
    internal long Work { get; private set; }

    /// <summary>
    /// Finds the rates.
    /// </summary>
    /// <param name="flows">The payments in any order, one at least. Those at the same time count as one.</param>
    /// <returns>The rates per unit of the times. There are none when no payment is above 0, or none below.</returns>
    public InterestRates Find(IReadOnlyList<CashFlow> flows)
    {
        var series = flows
            .GroupBy(flow => flow.Time.ToLowestTerms())
            .Select(group => new CashFlow(group.Sum(flow => flow.Amount), group.Key))
            .Where(flow => flow.Amount != 0)
            .OrderBy(flow => flow.Time)
            .ToList();

        if (series.Count < 2 || series.All(flow => flow.Amount > 0) || series.All(flow => flow.Amount < 0))
            return new([], [], true);

        var start = series[0].Time;
        var end = series[^1].Time;
        var total = series.Sum(flow => flow.Amount);
        var exactRate = ExactInterestRate.For([..series.Select(flow => flow with { Time = (flow.Time - start).ToLowestTerms() })]);

        // For rates below 0, time runs backwards from the last payment, and they come out from the largest to the smallest:
        var above = new DiscountedSeries([..series.Select(flow => (double)flow.Amount)], [..series.Select(flow => (flow.Time - start).ToDouble())], total);
        series.Reverse();
        var below = new DiscountedSeries([..series.Select(flow => (double)flow.Amount)], [..series.Select(flow => (end - flow.Time).ToDouble())], total);

        var findingsBelow = this.Search(below, exponent => RateOf(-exponent), exactRate);
        var findingsAbove = this.Search(above, RateOf, exactRate);
        IReadOnlyList<InterestRate> zero = total is 0 ? [new(EDecimal.Zero, EDecimal.Zero, ERational.Zero)] : [];
        return new(
            [..findingsBelow.Rates.Reverse(), ..zero, ..findingsAbove.Rates],
            [..findingsBelow.Doubts.Reverse(), ..findingsAbove.Doubts],
            findingsBelow.IsComplete && findingsAbove.IsComplete);
    }

    private static EDecimal RateOf(double logarithm)
    {
        var context = PrecisionContexts.Of(DIGITS);
        return EDecimal.FromDouble(logarithm).Exp(context).Subtract(EDecimal.One, context);
    }

    /// <summary>
    /// Finds the rates on one side of 0.
    /// </summary>
    /// <param name="series">The payments, counted from the first one for rates above 0 and from the last one for those below.</param>
    /// <param name="rateOf">Turns an exponent of the series into a rate.</param>
    /// <param name="exactRate">Tells whether a fraction is a rate, or null when none can be.</param>
    /// <returns>The rates in the order of their exponents.</returns>
    private InterestRates Search(DiscountedSeries series, Func<double, EDecimal> rateOf, ExactInterestRate? exactRate)
    {
        var rates = new List<InterestRate>();
        var doubts = new List<InterestRateDoubt>();
        var pieces = this.Divide(series, out var isComplete);
        foreach (var piece in Merge(pieces))
        {
            // Where the payments add up to 0, the rate 0 is known already, and a monotonic value has no further one next to it:
            var startsAtRate = piece.Start is { Exponent: 0, Value: { Low: 0, High: 0 } };
            var signs = piece.Start.Value.Sign * piece.End.Value.Sign;
            if (piece.IsMonotonic && (startsAtRate || signs > 0))
                continue;

            var isSingleRate = piece.IsMonotonic && signs < 0;
            var closest = isSingleRate ? this.CloseIn(series, piece) : piece;
            var first = rateOf(closest.Start.Exponent);
            var second = rateOf(closest.End.Exponent);
            var low = EDecimal.Min(first, second);
            var high = EDecimal.Max(first, second);
            var exact = startsAtRate ? null : exactRate?.FindIn(low, high, token);
            if (isSingleRate || exact is not null)
                rates.Add(new(low, high, exact));

            var holdsKnownRate = startsAtRate || exact is not null;
            if (!isSingleRate && !(holdsKnownRate && high.Subtract(low).CompareTo(SMALLEST_DISTANCE) < 0))
                doubts.Add(new(low, high, HasRate: signs < 0 && !holdsKnownRate));
        }

        return new(rates, doubts, isComplete);
    }

    /// <summary>
    /// Divides the range from the exponent 0 on until every piece which may hold a rate is either monotonic or as small as possible.
    /// </summary>
    /// <param name="series">The payments.</param>
    /// <param name="isComplete">False when this took too much work, so that part of the range was left out. Each side of 0 has half of what a search may take.</param>
    /// <returns>These pieces in ascending order, without those which hold no rate.</returns>
    private List<Piece> Divide(DiscountedSeries series, out bool isComplete)
    {
        var found = new List<Piece>();
        var open = new Stack<Piece>();
        var smallestWidth = SMALLEST_PIECE / series.Duration;
        var mostWork = this.Work + MathLimits.MAX_RATE_SEARCH_WORK / 2;
        var start = this.Evaluate(series, 0);
        var width = 1 / series.Duration;
        do
        {
            var end = this.Evaluate(series, start.Exponent + width);
            open.Push(new(start, end));
            while (open.TryPop(out var piece))
            {
                if (piece.HoldsNoRate)
                    continue;

                var middle = piece.Start.Exponent + piece.Width / 2;
                if (piece.IsMonotonic || piece.Width <= Math.Max(smallestWidth, middle * SMALLEST_RELATIVE_PIECE))
                {
                    found.Add(piece);
                    continue;
                }

                if (this.Work > mostWork)
                {
                    isComplete = false;
                    return found;
                }

                // Where no point has a sign any more, rounding hides the value, however small the pieces get:
                var point = this.Evaluate(series, middle);
                if (piece.Start.Value.Sign is 0 && point.Value.Sign is 0 && piece.End.Value.Sign is 0)
                {
                    found.Add(piece);
                    continue;
                }

                open.Push(new(point, piece.End));
                open.Push(new(piece.Start, point));
            }

            start = end;
            width *= 2;
        } while (!series.IsSettledFrom(start));

        isComplete = true;
        return found;
    }

    /// <summary>
    /// Joins pieces which belong to the same place: those which share a point whose value may be 0, and doubtful ones close to each other.
    /// </summary>
    /// <remarks>
    /// Where many rates lie close together, the doubtful pieces may be thousands, with gaps of the smallest width between them. Beyond
    /// a few places, one range for all of them says as much.
    /// </remarks>
    private static List<Piece> Merge(List<Piece> pieces)
    {
        var merged = Merge(pieces, LARGEST_GAP);
        return merged.Count(piece => !piece.IsMonotonic) <= MAX_DOUBTFUL_PLACES ? merged : Merge(merged, double.PositiveInfinity);
    }

    private static List<Piece> Merge(List<Piece> pieces, double largestGap)
    {
        var merged = new List<Piece>();
        foreach (var piece in pieces)
        {
            if (merged.Count > 0 && BelongTogether(merged[^1], piece, largestGap))
                merged[^1] = new(merged[^1].Start, piece.End);
            else
                merged.Add(piece);
        }

        return merged;
    }

    private static bool BelongTogether(Piece first, Piece second, double largestGap) => !first.IsMonotonic && !second.IsMonotonic
        ? second.Start.Exponent - first.End.Exponent <= largestGap
        : ReferenceEquals(first.End, second.Start) && second.Start.Value.Sign is 0;

    /// <summary>
    /// Closes in on the only rate of a piece, until rounding hides the sign of the value.
    /// </summary>
    private Piece CloseIn(DiscountedSeries series, Piece piece)
    {
        var start = piece.Start;
        var end = piece.End;
        while (this.MiddleOf(series, start, end) is { } middle)
        {
            if (middle.Value.Sign is 0)
                return new(this.Approach(series, start, middle), this.Approach(series, end, middle));

            if (middle.Value.Sign == start.Value.Sign)
                start = middle;
            else
                end = middle;
        }

        return new(start, end);
    }

    /// <summary>
    /// Finds the point closest to one without a certain sign whose value still has one.
    /// </summary>
    private DiscountedPoint Approach(DiscountedSeries series, DiscountedPoint certain, DiscountedPoint uncertain)
    {
        while (this.MiddleOf(series, certain, uncertain) is { } middle)
        {
            if (middle.Value.Sign is 0)
                uncertain = middle;
            else
                certain = middle;
        }

        return certain;
    }

    /// <summary>
    /// The point between two others, or null when no floating-point number lies between them.
    /// </summary>
    private DiscountedPoint? MiddleOf(DiscountedSeries series, DiscountedPoint first, DiscountedPoint second)
    {
        var low = Math.Min(first.Exponent, second.Exponent);
        var high = Math.Max(first.Exponent, second.Exponent);
        var middle = low + (high - low) / 2;
        return middle > low && middle < high ? this.Evaluate(series, middle) : null;
    }

    private DiscountedPoint Evaluate(DiscountedSeries series, double exponent)
    {
        token.ThrowIfCancellationRequested();
        this.Work += series.Count;
        return series.At(exponent);
    }

    /// <summary>
    /// A part of the range between two exponents.
    /// </summary>
    private sealed record Piece(DiscountedPoint Start, DiscountedPoint End)
    {
        private readonly Bounds slope = Start.SlopeUpTo(End);

        public double Width => this.End.Exponent - this.Start.Exponent;

        /// <summary>
        /// Whether the value only falls or only grows, so that it is 0 once at most.
        /// </summary>
        public bool IsMonotonic => this.slope.Sign is not 0;

        /// <summary>
        /// Whether the value is never 0: either its bounds say so, or it is too far from 0 at both ends to get there and back with its slope.
        /// </summary>
        public bool HoldsNoRate => this.Start.ValueUpTo(this.End).Sign is not 0
            || (this.Start.Value.Sign * this.End.Value.Sign > 0 && (this.Start.Value.SmallestSize + this.End.Value.SmallestSize) * (1 - 1e-12) > this.Width * this.slope.LargestSize);
    }
}