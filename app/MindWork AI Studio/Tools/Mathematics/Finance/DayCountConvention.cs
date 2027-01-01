namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// How the days between two payments become a fraction of a year.
/// </summary>
/// <remarks>
/// Contracts, spreadsheets, and textbooks use different ones, and the same payments have another rate with each of
/// them. So a tool never picks one by itself. The numbers in the names follow market practice, see Name.
/// </remarks>
public enum DayCountConvention
{
    /// <summary>
    /// The days of the calendar, and 365 days for every year. Spreadsheet programs count this way in XNPV and XIRR.
    /// </summary>
    ACT_365 = 0,

    /// <summary>
    /// The days of the calendar, and 360 days for every year, as on the money market.
    /// </summary>
    ACT_360,

    /// <summary>
    /// The days of the calendar, those of a leap year divided by 366 and all others by 365.
    /// </summary>
    ACT_ACT,

    /// <summary>
    /// 30 days for every month and 360 for every year, where the 31st counts as the 30th. The last day of February stays what it is.
    /// </summary>
    THIRTY_E_360,
}