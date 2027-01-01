using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Counts the days between two dates as fractions of a year.
/// </summary>
public static class DayCountConventionExtensions
{
    private const int DAYS_OF_LEAP_YEAR = 366;

    /// <param name="convention">How to count the days.</param>
    extension(DayCountConvention convention)
    {
        /// <summary>
        /// The usual name, by which a model chooses the convention.
        /// </summary>
        public string Name => convention switch
        {
            DayCountConvention.ACT_365 => "act/365",
            DayCountConvention.ACT_360 => "act/360",
            DayCountConvention.ACT_ACT => "act/act",
            DayCountConvention.THIRTY_E_360 => "30E/360",
            _ => throw new ArgumentOutOfRangeException(nameof(convention), convention, "Nobody knows this way of counting days."),
        };

        /// <summary>
        /// The time between two dates in years, as an exact fraction.
        /// </summary>
        /// <param name="start">The first day, which counts.</param>
        /// <param name="end">The last day, which does not count; not before the first one.</param>
        /// <returns>The time in years, 0 for the same day.</returns>
        public ERational YearsBetween(DateOnly start, DateOnly end)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
            return convention switch
            {
                DayCountConvention.ACT_365 => ERational.Create(end.DayNumber - start.DayNumber, 365),
                DayCountConvention.ACT_360 => ERational.Create(end.DayNumber - start.DayNumber, 360),
                DayCountConvention.ACT_ACT => PartOfYearBefore(end) + ERational.FromInt32(end.Year - start.Year) - PartOfYearBefore(start),
                DayCountConvention.THIRTY_E_360 => ERational.Create(CountDaysOfMonthsWith30Days(start, end), 360),
                _ => throw new ArgumentOutOfRangeException(nameof(convention), convention, "Nobody knows this way of counting days."),
            };
        }
    }

    /// <summary>
    /// How much of its year lies before a date. The difference of two such parts leaves out nothing, since every full year counts as 1.
    /// </summary>
    private static ERational PartOfYearBefore(DateOnly date) => ERational.Create(date.DayOfYear - 1, DateTime.IsLeapYear(date.Year) ? DAYS_OF_LEAP_YEAR : 365);

    private static int CountDaysOfMonthsWith30Days(DateOnly start, DateOnly end) =>
        360 * (end.Year - start.Year) + 30 * (end.Month - start.Month) + Math.Min(end.Day, 30) - Math.Min(start.Day, 30);
}