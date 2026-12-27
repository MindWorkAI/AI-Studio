using System.Globalization;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Writes the numbers which a chart shows, in the language of the app.
/// </summary>
/// <remarks>
/// The numbers which only the browser knows, such as the ticks of an axis, follow the same rules in
/// chat-chart.js: keep both in step. The table of a chart is its data and stays exact and the same in every
/// language, see ChatChartMarkdown.
/// </remarks>
public static class ChatChartNumberFormat
{
    private const int SIGNIFICANT_DIGITS = 6;
    private const int MIN_DECIMALS = 2;

    /// <summary>
    /// A tiny or a huge number keeps its exponent, e.g., a physical constant, as in the table of the chart.
    /// </summary>
    private const double FIRST_WITHOUT_EXPONENT = 1e-6;
    private const double FIRST_WITH_EXPONENT_AGAIN = 1e15;

    /// <summary>
    /// From this number on, a separator groups the thousands. A smaller one, e.g., a year, reads better without.
    /// </summary>
    private const double FIRST_WITH_SEPARATOR = 10_000;

    /// <summary>
    /// Writes a number with up to six significant digits, or with up to two decimals when that shows more of it.
    /// </summary>
    public static string Display(double value, CultureInfo culture)
    {
        var magnitude = Math.Abs(value);
        if (magnitude is > 0 and < FIRST_WITHOUT_EXPONENT or >= FIRST_WITH_EXPONENT_AGAIN)
            return value.ToString($"0.{Optional(SIGNIFICANT_DIGITS - 1)}E0", culture);

        var exponent = magnitude > 0 ? (int)Math.Floor(Math.Log10(magnitude)) : 0;
        var decimals = Math.Max(MIN_DECIMALS, SIGNIFICANT_DIGITS - 1 - exponent);
        var digits = magnitude >= FIRST_WITH_SEPARATOR ? "#,##0" : "0";
        return value.ToString($"{digits}.{Optional(decimals)}", culture);
    }

    /// <summary>
    /// Writes a share, e.g., 0.255, as a percentage with one decimal.
    /// </summary>
    public static string DisplayPercentage(double share, CultureInfo culture) => share.ToString("P1", culture);

    /// <summary>
    /// The decimals of a format, which stay out when they are zero.
    /// </summary>
    private static string Optional(int decimals) => new('#', decimals);
}