namespace AIStudio.Chat.Charts;

/// <summary>
/// What a model asked to show as a chart: the kind of chart, its texts, and its data, but no colors.
/// </summary>
/// <remarks>
/// The renderer assigns the colors from the fixed slots of the chart design system, in the order of
/// the series. Every spec which reaches a message passed <see cref="ChatChartValidator"/>.
/// </remarks>
public sealed class ChatChartSpec
{
    /// <summary>
    /// The kind of chart.
    /// </summary>
    public ChatChartType Type { get; set; } = ChatChartType.BAR;

    /// <summary>
    /// The title, which states what the chart shows.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// An optional second line below the title, e.g., the period or the source of the data.
    /// </summary>
    public string? Subtitle { get; set; }

    /// <summary>
    /// The optional unit of all values, e.g., "%" or "million EUR".
    /// </summary>
    public string? Unit { get; set; }

    /// <summary>
    /// What the entries of the x axis are.
    /// </summary>
    public ChatChartAxis XAxis { get; set; } = ChatChartAxis.CATEGORY;

    /// <summary>
    /// The optional name of the x axis, which is also the header of the first column of the table.
    /// </summary>
    public string? XLabel { get; set; }

    /// <summary>
    /// The entries of the x axis: the categories, timestamps, or numbers, depending on <see cref="XAxis"/>.
    /// </summary>
    public List<string> X { get; set; } = [];

    /// <summary>
    /// The series, each with one value per entry of <see cref="X"/>.
    /// </summary>
    public List<ChatChartSeries> Series { get; set; } = [];

    /// <summary>
    /// An optional entry of <see cref="X"/> to put in focus, shown with a band behind it.
    /// </summary>
    public string? Highlight { get; set; }

    /// <summary>
    /// Copies the spec, so that a clone of a message never shares it.
    /// </summary>
    public ChatChartSpec DeepClone() => new()
    {
        Type = this.Type,
        Title = this.Title,
        Subtitle = this.Subtitle,
        Unit = this.Unit,
        XAxis = this.XAxis,
        XLabel = this.XLabel,
        X = [..this.X],
        Series = [..this.Series.Select(series => series.DeepClone())],
        Highlight = this.Highlight,
    };
}