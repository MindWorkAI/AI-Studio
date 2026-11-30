namespace AIStudio.Chat.Charts;

/// <summary>
/// The kinds of charts a model may show in a chat answer, as the chart design system defines them.
/// </summary>
/// <remarks>
/// Deliberately no dual axes, no 3D, and no radar: the design system leaves them out, because they
/// are easy to misread.
/// </remarks>
public enum ChatChartType
{
    /// <summary>
    /// Vertical bars, one group per category.
    /// </summary>
    BAR,

    /// <summary>
    /// Horizontal bars, for long category names or rankings.
    /// </summary>
    HBAR,

    /// <summary>
    /// Vertical bars stacked per category, for parts of a whole over categories.
    /// </summary>
    STACKED,

    /// <summary>
    /// Lines, for developments over an ordered axis.
    /// </summary>
    LINE,

    /// <summary>
    /// Filled lines, for volumes over an ordered axis.
    /// </summary>
    AREA,

    /// <summary>
    /// A ring of the parts of one whole, with five parts at most.
    /// </summary>
    DONUT,

    /// <summary>
    /// Points on two numeric axes, with three series at most.
    /// </summary>
    SCATTER,

    /// <summary>
    /// A grid of cells: the categories are the columns, the series the rows.
    /// </summary>
    HEATMAP,

    /// <summary>
    /// Key figures as tiles: the categories name the figures, one series holds their values.
    /// </summary>
    KPI,
}