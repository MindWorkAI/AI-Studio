using System.Diagnostics.CodeAnalysis;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// How far apart regular payments lie on the calendar: a number of whole months, or of whole weeks.
/// </summary>
/// <remarks>
/// Only such rhythms have dates of their own. With ten payments per year, nobody can tell when the second one is due.
/// </remarks>
public sealed record PaymentRhythm
{
    private const int MONTHS_PER_YEAR = 12;

    private const int WEEKS_PER_YEAR = 52;

    private const int DAYS_PER_WEEK = 7;

    private PaymentRhythm(int months, int weeks)
    {
        this.Months = months;
        this.Weeks = weeks;
    }

    /// <summary>
    /// The numbers of payments per year which have a rhythm, smallest first.
    /// </summary>
    public static IReadOnlyList<int> KnownPeriodsPerYear { get; } = [1, 2, 3, 4, 6, 12, 13, 26, 52];

    /// <summary>
    /// How many months lie between two payments; 0 when it is weeks.
    /// </summary>
    public int Months { get; }

    /// <summary>
    /// How many weeks lie between two payments; 0 when it is months.
    /// </summary>
    public int Weeks { get; }

    /// <summary>
    /// The time between two payments in years, where a year has 12 equal months or 52 weeks.
    /// </summary>
    public ERational Years => this.Months > 0 ? ERational.Create(this.Months, MONTHS_PER_YEAR) : ERational.Create(this.Weeks, WEEKS_PER_YEAR);

    /// <summary>
    /// The rhythm of a number of payments per year.
    /// </summary>
    /// <param name="periodsPerYear">How many payments a year has, such as 12 for monthly ones.</param>
    /// <param name="rhythm">The rhythm; null when the method returns false.</param>
    /// <returns>False when the payments do not lie whole months or weeks apart.</returns>
    public static bool TryOf(int periodsPerYear, [NotNullWhen(true)] out PaymentRhythm? rhythm)
    {
        rhythm = !KnownPeriodsPerYear.Contains(periodsPerYear)
            ? null
            : MONTHS_PER_YEAR % periodsPerYear is 0
                ? new(MONTHS_PER_YEAR / periodsPerYear, 0)
                : new(0, WEEKS_PER_YEAR / periodsPerYear);
        return rhythm is not null;
    }

    /// <summary>
    /// When a payment is due.
    /// </summary>
    /// <remarks>
    /// Every date is counted from the first one, so payments on the 31st are due on the last day of a shorter month, and on the 31st again after it.
    /// </remarks>
    /// <param name="first">When the first payment is due.</param>
    /// <param name="index">How many payments come before this one.</param>
    /// <returns>The date.</returns>
    public DateOnly DateOf(DateOnly first, int index) => this.Months > 0 ? first.AddMonths(this.Months * index) : first.AddDays(this.Weeks * DAYS_PER_WEEK * index);
}