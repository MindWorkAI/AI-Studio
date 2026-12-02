namespace AIStudio.Chat.Charts;

/// <summary>
/// Colors the cells of a heatmap from the sequential scale of the chart design system.
/// </summary>
/// <remarks>
/// The copy of ECharts which comes with the app is its common build, which lacks heatmaps and visual maps.
/// The chat therefore draws a heatmap as a grid of its own, see ChatChartBlock: every cell gets one of the
/// nine steps of the scale, from mist to forest, and a text color which stays readable on it.
/// </remarks>
public static class ChatChartHeatmap
{
    /// <summary>
    /// From this step on, the scale is dark enough for light text.
    /// </summary>
    private const int FIRST_DARK_STEP = 5;

    private const string TEXT_ON_LIGHT = "#172a24";
    private const string TEXT_ON_DARK = "#fffefa";

    /// <summary>
    /// The step of the scale for a value: 0 for the smallest value, the last step for the largest one, and the
    /// middle step when all values are the same.
    /// </summary>
    public static int StepOf(double value, double min, double max, int steps)
    {
        if (steps <= 1 || max <= min)
            return steps / 2;

        var step = (int)Math.Round((value - min) / (max - min) * (steps - 1), MidpointRounding.AwayFromZero);
        return Math.Clamp(step, 0, steps - 1);
    }

    /// <summary>
    /// The colors of a cell: its background from the scale, and the color of its text.
    /// </summary>
    public static (string Background, string Text) CellColors(double value, double min, double max, ChatChartTheme theme)
    {
        var step = StepOf(value, min, max, theme.Sequential.Count);
        return (theme.Sequential[step], step >= FIRST_DARK_STEP ? TEXT_ON_DARK : TEXT_ON_LIGHT);
    }

    /// <summary>
    /// The CSS gradient of the scale, for the legend below the grid.
    /// </summary>
    public static string LegendGradient(ChatChartTheme theme) => $"linear-gradient(to right, {string.Join(", ", theme.Sequential)})";
}