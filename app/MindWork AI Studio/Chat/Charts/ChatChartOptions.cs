using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat.Charts.Options;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Turns a chart spec into an ECharts option, styled after the chart design system.
/// </summary>
/// <remarks>
/// The option is plain JSON, without functions, so that it can travel to the browser as it is: labels use
/// the templates of ECharts, such as {b}. Numbers and times which only the browser knows, i.e., those of the
/// axes and the tooltip, get their format there, see chat-chart.js. ECharts shows all times in UTC, so that
/// they appear as ChatChartTimeFormat gives them. A KPI chart gets no option, see UsesECharts. The rules of the
/// design system shape the option: hairline grid, no left axis line, at most five ticks, bars rounded only
/// at their data end, lines of 2 px with markers only on hover, a legend above the plot from two series on,
/// and the highlight as a band of sun behind its entry, or as a frame of sun around its cells in a heatmap.
/// Every family of charts has a builder of its own, see ChartOptionBuilder.
/// </remarks>
public static class ChatChartOptions
{
    /// <summary>
    /// Whether the chart is drawn with ECharts. A KPI chart shows its figures as tiles instead, see ChatChartFigures.
    /// </summary>
    public static bool UsesECharts(ChatChartSpec spec) => spec.Type is not ChatChartType.KPI;

    /// <summary>
    /// The height of the plot in pixels, which grows with the number of rows where a chart has them.
    /// </summary>
    public static int PlotHeight(ChatChartSpec spec) => spec.Type switch
    {
        ChatChartType.HBAR => Math.Clamp(80 + 32 * spec.X.Count, 240, 720),
        ChatChartType.DONUT => 300,
        ChatChartType.HEATMAP => HeatmapOptionBuilder.PlotHeight(spec),
        _ => 320,
    };

    /// <summary>
    /// Builds the ECharts option of a chart.
    /// </summary>
    /// <param name="spec">A spec which passed ChatChartValidator.</param>
    /// <param name="theme">The colors for the light or the dark app.</param>
    /// <param name="culture">The culture of the language of the app.</param>
    public static JsonObject Build(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture)
    {
        ChartOptionBuilder builder = spec.Type switch
        {
            ChatChartType.BAR or ChatChartType.HBAR or ChatChartType.STACKED => new BarOptionBuilder(spec, theme, culture),
            ChatChartType.LINE or ChatChartType.AREA => new LineOptionBuilder(spec, theme, culture),
            ChatChartType.DONUT => new DonutOptionBuilder(spec, theme, culture),
            ChatChartType.SCATTER => new ScatterOptionBuilder(spec, theme, culture),
            ChatChartType.HEATMAP => new HeatmapOptionBuilder(spec, theme, culture),
            _ => throw new ArgumentException($"A chart of the type {spec.Type} is not drawn with ECharts, see UsesECharts.", nameof(spec)),
        };

        return builder.Build();
    }
}