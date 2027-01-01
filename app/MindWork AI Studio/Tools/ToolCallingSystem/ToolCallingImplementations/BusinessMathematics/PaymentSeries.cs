using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// All payments of a call, either one period apart or with dates.
/// </summary>
/// <param name="Groups">The payments in the order of the model, one group at least. Either all of them have a date, or none has.</param>
/// <param name="Rhythm">How far apart the regular payments lie, or null when nobody needs to know. Repeated payments with a date need it.</param>
internal sealed record PaymentSeries(IReadOnlyList<PaymentGroup> Groups, PaymentRhythm? Rhythm)
{
    /// <summary>
    /// How many payments there are, each of the repeated ones counted.
    /// </summary>
    public int Count => this.Groups.Sum(group => group.Count);

    /// <summary>
    /// What is left when all payments are added up without any interest.
    /// </summary>
    public EDecimal Total => this.Groups.Aggregate(EDecimal.Zero, (sum, group) => sum.Add(group.Amount.Multiply(group.Count)));

    /// <summary>
    /// The date of the first payment, or null for payments without dates.
    /// </summary>
    public DateOnly? FirstDate => this.Groups[0].Date;

    /// <summary>
    /// The latest date of a payment, or null for payments without dates.
    /// </summary>
    public DateOnly? LastDate => this.Groups.Max(group => group.Date is { } date ? this.DateOf(group, date, group.Count - 1) : (DateOnly?)null);

    /// <summary>
    /// The payments one period apart, the first one at the time 0.
    /// </summary>
    /// <param name="length">How long a period is, in the unit of time in which the rate counts.</param>
    public IReadOnlyList<CashFlow> ByPeriod(ERational length) => [..this.Groups.SelectMany(group => Enumerable.Repeat(group.Amount, group.Count)).Select((amount, index) => new CashFlow(amount, length.Multiply(index)))];

    /// <summary>
    /// The payments with the years since the first one. They need dates.
    /// </summary>
    /// <param name="yearsBetween">Measures the time between two dates in years.</param>
    public IReadOnlyList<CashFlow> ByDate(Func<DateOnly, DateOnly, ERational> yearsBetween)
    {
        if (this.FirstDate is not { } start)
            throw new InvalidOperationException("The payments have no dates.");

        return [..this.Groups.SelectMany(group => Enumerable.Range(0, group.Count).Select(index => new CashFlow(group.Amount, yearsBetween(start, this.DateOf(group, group.Date ?? start, index)))))];
    }

    private DateOnly DateOf(PaymentGroup group, DateOnly first, int index) => group.Count is 1 || this.Rhythm is null ? first : this.Rhythm.DateOf(first, index);
}