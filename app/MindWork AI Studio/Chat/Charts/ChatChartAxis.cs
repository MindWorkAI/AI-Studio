namespace AIStudio.Chat.Charts;

/// <summary>
/// What the values on the x axis of a chart are.
/// </summary>
public enum ChatChartAxis
{
    /// <summary>
    /// Names, shown in the given order.
    /// </summary>
    CATEGORY,

    /// <summary>
    /// Points in time, as ISO 8601 timestamps with an offset, strictly increasing.
    /// </summary>
    TIME,

    /// <summary>
    /// Numbers, written with a period as the decimal separator.
    /// </summary>
    NUMBER,
}