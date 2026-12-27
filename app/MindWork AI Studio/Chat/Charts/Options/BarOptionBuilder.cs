using System.Globalization;
using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts.Options;

/// <summary>
/// Builds the charts with bars: vertical, horizontal, and stacked ones.
/// </summary>
public sealed class BarOptionBuilder(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture) : ChartOptionBuilder(spec.Type is ChatChartType.HBAR ? FromTheBottomUp(spec) : spec, theme, culture)
{
    private const int MAX_BAR_WIDTH = 48;

    private bool IsHorizontal => this.Spec.Type is ChatChartType.HBAR;

    private bool IsStacked => this.Spec.Type is ChatChartType.STACKED;

    #region Overrides of ChartOptionBuilder

    protected override JsonObject Tooltip()
    {
        var tooltip = base.Tooltip();
        if (this.Spec.XAxis is not ChatChartAxis.TIME)
            return tooltip;

        // The tooltip of a single bar names its category, but not its time. The one of the axis has a heading:
        tooltip["trigger"] = "axis";
        tooltip["axisPointer"] = new JsonObject { ["type"] = "none" };
        return tooltip;
    }

    protected override void AddChart(JsonObject option)
    {
        if (this.HasLegend)
            option["legend"] = this.Legend();

        if (this.IsHorizontal)
        {
            option["grid"] = Grid(this.Spec.XLabel, this.Spec.Unit, this.HasLegend);
            option["xAxis"] = this.ValueAxis(isVertical: false);
            option["yAxis"] = this.CategoryAxis(this.Spec.X, isVertical: true);
        }
        else
        {
            option["grid"] = Grid(this.Spec.Unit, this.Spec.XLabel, this.HasLegend);
            option["xAxis"] = this.EntryAxis();
            option["yAxis"] = this.ValueAxis(isVertical: true);
        }

        var series = new JsonArray([..this.Spec.Series.Select((_, index) => this.Bars(index))]);
        if (this.HighlightIndex >= 0 && this.Spec.XAxis is ChatChartAxis.CATEGORY)
            series[0]!["markArea"] = this.SunBand(this.IsHorizontal ? "yAxis" : "xAxis");

        option["series"] = series;
    }

    #endregion

    /// <summary>
    /// Turns the rows of horizontal bars around, since ECharts draws them from the bottom up. Within a row, it draws
    /// the bars from the top down.
    /// </summary>
    /// <remarks>
    /// ECharts can invert the axis instead. In version 6.1.0, though, the band behind an entry of an inverted axis
    /// then stands behind the entry after it.
    /// </remarks>
    private static ChatChartSpec FromTheBottomUp(ChatChartSpec spec)
    {
        var turned = spec.DeepClone();
        turned.X.Reverse();
        foreach (var series in turned.Series)
            series.Data.Reverse();

        return turned;
    }

    private JsonObject Bars(int seriesIndex)
    {
        var series = this.Spec.Series[seriesIndex];
        var isInnerPart = this.IsStacked && seriesIndex < this.Spec.Series.Count - 1;
        var bars = new JsonObject
        {
            ["name"] = series.Name,
            ["type"] = "bar",
            ["data"] = new JsonArray([..series.Data.Select((value, index) => this.Bar(index, value))]),
            ["barMaxWidth"] = MAX_BAR_WIDTH,
            ["barGap"] = "8%",
            ["barCategoryGap"] = "32%",
            ["itemStyle"] = new JsonObject
            {
                ["borderRadius"] = isInnerPart ? new JsonArray(0, 0, 0, 0) : RoundedEnd(this.EndOfBar(isNegative: false)),
                ["borderColor"] = this.Theme.Plot,

                // A border of half the gap on each mark leaves the full gap between two stacked marks:
                ["borderWidth"] = this.IsStacked ? MARK_GAP / 2 : 0,
            },
            ["emphasis"] = new JsonObject { ["focus"] = "series" },
        };

        if (this.IsStacked)
            bars["stack"] = "total";

        return bars;
    }

    /// <summary>
    /// One bar. The highlighted one gets a direct label, the only one of the chart, unless it is a part of a stack.
    /// </summary>
    private JsonNode Bar(int index, double value)
    {
        var point = this.Point(index, value);
        var hasLabel = index == this.HighlightIndex && !this.IsStacked;
        var isNegative = value < 0;
        if (!hasLabel && !isNegative)
            return point;

        var bar = new JsonObject { ["value"] = point };
        var end = this.EndOfBar(isNegative);
        if (hasLabel)
            bar["label"] = this.ValueLabel(value, end);

        if (isNegative)
            bar["itemStyle"] = new JsonObject { ["borderRadius"] = RoundedEnd(end) };

        return bar;
    }

    /// <summary>
    /// The side on which a bar ends, seen from the zero.
    /// </summary>
    private string EndOfBar(bool isNegative)
    {
        if (this.IsHorizontal)
            return isNegative ? "left" : "right";

        return isNegative ? "bottom" : "top";
    }

    /// <summary>
    /// The radius of each corner of a bar, clockwise from the top left one, which rounds only one end of the bar.
    /// </summary>
    private static JsonArray RoundedEnd(string end) => end switch
    {
        "right" => new(0, MARK_RADIUS, MARK_RADIUS, 0),
        "left" => new(MARK_RADIUS, 0, 0, MARK_RADIUS),
        "bottom" => new(0, 0, MARK_RADIUS, MARK_RADIUS),
        _ => new(MARK_RADIUS, MARK_RADIUS, 0, 0),
    };
}