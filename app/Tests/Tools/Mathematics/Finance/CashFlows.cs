using System.Globalization;

using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Series of payments for the tests.
/// </summary>
internal static class CashFlows
{
    /// <summary>
    /// Payments one period apart, the first one at the time 0.
    /// </summary>
    public static IReadOnlyList<CashFlow> Of(params IEnumerable<decimal> amounts) => [..amounts.Select((amount, index) => new CashFlow(EDecimal.FromDecimal(amount), ERational.FromInt32(index)))];

    /// <summary>
    /// A loan: what somebody gets, and equal payments from one period later on.
    /// </summary>
    public static IReadOnlyList<CashFlow> OfLoan(decimal amount, decimal payment, int count) => Of([amount, ..Enumerable.Repeat(-payment, count)]);

    /// <summary>
    /// Payments with dates, whose times are counted in years from the first one.
    /// </summary>
    public static IReadOnlyList<CashFlow> OfDates(DayCountConvention convention, IReadOnlyList<string> dates, params IReadOnlyList<decimal> amounts) =>
        [..amounts.Select((amount, index) => new CashFlow(EDecimal.FromDecimal(amount), convention.YearsBetween(Date(dates[0]), Date(dates[index]))))];

    /// <summary>
    /// The example with five dates from https://support.microsoft.com/en-us/office/xirr-function-de1242ec-6477-445b-b11b-a303ad9adc9d.
    /// </summary>
    public static IReadOnlyList<CashFlow> OfExcelDates { get; } = OfDates(DayCountConvention.ACT_365, ["2008-01-01", "2008-03-01", "2008-10-30", "2009-02-15", "2009-04-01"], -10_000, 2_750, 4_250, 3_250, 2_750);

    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}