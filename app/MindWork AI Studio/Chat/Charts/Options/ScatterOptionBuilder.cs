using System.Globalization;
using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts.Options;

/// <summary>
/// Builds a scatter chart, whose x axis holds numbers.
/// </summary>
public sealed class ScatterOptionBuilder(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture) : ChartOptionBuilder(spec, theme, culture)
{
    private const int HIGHLIGHTED_POINT_SIZE = 14;

    #region Overrides of ChartOptionBuilder

    protected override void AddChart(JsonObject option)
    {
        if (this.HasLegend)
            option["legend"] = this.Legend();

        option["grid"] = Grid(this.Spec.Unit, this.Spec.XLabel, this.HasLegend);
        option["xAxis"] = this.EntryAxis();
        option["yAxis"] = this.ValueAxis(isVertical: true);

        var highlightedValues = this.Spec.Series.SelectMany(series => series.Data.Where((_, index) => this.IsHighlighted(index))).ToList();
        option["series"] = new JsonArray([..this.Spec.Series.Select(series => this.Points(series, highlightedValues))]);
    }

    #endregion

    /// <summary>
    /// Whether an entry belongs to the highlight: the same place on the x axis may have several points.
    /// </summary>
    private bool IsHighlighted(int index) => string.Equals(this.Spec.X[index], this.Spec.Highlight, StringComparison.Ordinal);

    private JsonObject Points(ChatChartSeries series, IReadOnlyList<double> highlightedValues) => new()
    {
        ["name"] = series.Name,
        ["type"] = "scatter",

        // Without these, the tooltip of a point leaves out its place on the x axis:
        ["dimensions"] = new JsonArray(this.Spec.XLabel ?? "x", this.Spec.Unit ?? "y"),
        ["encode"] = new JsonObject { ["x"] = 0, ["y"] = 1, ["tooltip"] = new JsonArray(0, 1) },
        ["symbolSize"] = MARKER_SIZE,
        ["itemStyle"] = new JsonObject { ["borderColor"] = this.Theme.Plot, ["borderWidth"] = MARK_GAP },
        ["emphasis"] = new JsonObject { ["focus"] = "series" },
        ["data"] = new JsonArray([..series.Data.Select((value, index) => this.IsHighlighted(index) ? this.HighlightedPoint(index, value, highlightedValues) : this.Point(index, value))]),
    };

    private JsonObject HighlightedPoint(int index, double value, IReadOnlyList<double> highlightedValues) => new()
    {
        ["value"] = this.Point(index, value),
        ["symbolSize"] = HIGHLIGHTED_POINT_SIZE,
        ["label"] = this.PointLabel(value, highlightedValues),
    };
}