using System.Globalization;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Shows the timestamps of a chart as the model wrote them, never converted to the time zone of the computer.
/// </summary>
/// <remarks>
/// A model writes the times of its data, e.g., midnight in Berlin as 2026-07-01T00:00:00+02:00. In another time
/// zone, the chart would otherwise show the evening before, and sort the value into the month before.
/// </remarks>
public static class ChatChartTimeFormat
{
    /// <summary>
    /// The times which a chart shows for its timestamps: the written ones, without their offsets.
    /// </summary>
    /// <remarks>
    /// The offset may change within a chart, e.g., with daylight saving time. When the clock went back in between,
    /// so that the written times no longer increase, the chart shows all times in UTC.
    /// </remarks>
    /// <param name="timestamps">Timestamps which passed ChatChartValidator.</param>
    public static IReadOnlyList<DateTime> WrittenTimes(IReadOnlyList<string> timestamps)
    {
        var instants = timestamps.Select(timestamp => ChatChartValidator.TryReadTimestamp(timestamp, out var instant) ? instant : default).ToList();
        var written = instants.Select(instant => instant.DateTime).ToList();
        var increases = written.Zip(written.Skip(1), (earlier, later) => earlier < later).All(isLater => isLater);
        return increases ? written : [.. instants.Select(instant => instant.UtcDateTime)];
    }

    /// <summary>
    /// Whether the times are dates: all of them are midnight.
    /// </summary>
    public static bool AreDates(IReadOnlyList<DateTime> times) => times.All(time => time.TimeOfDay == TimeSpan.Zero);

    /// <summary>
    /// Writes the timestamps for the table of the chart: dates without their time, anything else as the model wrote it.
    /// </summary>
    /// <param name="timestamps">Timestamps which passed ChatChartValidator.</param>
    public static IReadOnlyList<string> ForTheTable(IReadOnlyList<string> timestamps)
    {
        var times = WrittenTimes(timestamps);
        return AreDates(times) ? [.. times.Select(time => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))] : timestamps;
    }

    /// <summary>
    /// Writes the timestamps in the language of the app, as the names of categories.
    /// </summary>
    /// <param name="timestamps">Timestamps which passed ChatChartValidator.</param>
    /// <param name="culture">The culture of the language of the app.</param>
    public static IReadOnlyList<string> AsCategories(IReadOnlyList<string> timestamps, CultureInfo culture)
    {
        var times = WrittenTimes(timestamps);
        var format = AreDates(times) ? "d" : "g";
        return [.. times.Select(time => time.ToString(format, culture))];
    }

    /// <summary>
    /// Writes a time for ECharts, which shows every time in UTC, see ChatChartOptions.
    /// </summary>
    public static string ForECharts(DateTime time) => time.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}