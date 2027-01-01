using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Measures the time between two dates the way the law of the European Union does for the annual percentage rate of charge.
/// </summary>
/// <remarks>
/// It counts whole years, months, or weeks from the last date backwards, where a year has 12 equal months or 52 weeks. The days
/// which are left are divided by the 365 or 366 days of the year which ends with them. The rule stands in the directives on
/// consumer credits, now in annex III of (EU) 2023/2225, part I, remark c, and on credits for homes, and in Germany in the
/// annex to section 16 of the PAngV, number 1 c.
/// </remarks>
public static class ConsumerCreditTime
{
    private const int MONTHS_PER_YEAR = 12;

    private const int WEEKS_PER_YEAR = 52;

    private const int DAYS_PER_WEEK = 7;

    /// <summary>
    /// The time between two dates in years, as an exact fraction.
    /// </summary>
    /// <param name="start">The first day, which does not count.</param>
    /// <param name="end">The last day, which counts; not before the first one.</param>
    /// <param name="rhythm">How far apart the payments lie, which decides whether whole years, months, or weeks are counted.</param>
    /// <returns>The time in years, 0 for the same day.</returns>
    public static ERational YearsBetween(DateOnly start, DateOnly end, PaymentRhythm rhythm)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        if (rhythm.Months is 0)
        {
            var weeks = (end.DayNumber - start.DayNumber) / DAYS_PER_WEEK;
            return ERational.Create(weeks, WEEKS_PER_YEAR) + RemainingDays(start, end.AddDays(-weeks * DAYS_PER_WEEK));
        }

        var months = (end.Year - start.Year) * MONTHS_PER_YEAR + end.Month - start.Month;
        if (end.AddMonths(-months) < start)
            months--;

        // Payments once a year count whole years, so the rest may have hundreds of days:
        if (rhythm.Months is MONTHS_PER_YEAR)
            months -= months % MONTHS_PER_YEAR;

        return ERational.Create(months, MONTHS_PER_YEAR) + RemainingDays(start, end.AddMonths(-months));
    }

    private static ERational RemainingDays(DateOnly start, DateOnly end) => ERational.Create(end.DayNumber - start.DayNumber, end.DayNumber - end.AddYears(-1).DayNumber);
}