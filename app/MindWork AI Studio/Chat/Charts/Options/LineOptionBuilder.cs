using System.Globalization;
using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts.Options;

/// <summary>
/// Builds the charts with lines, with or without a filled area below them.
/// </summary>
public sealed class LineOptionBuilder(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture) : ChartOptionBuilder(spec, theme, culture)
{
    private const int LINE_WIDTH = 2;
    private const double AREA_OPACITY = 0.16;
    private const int END_LABEL_WIDTH = 88;

    /// <summary>
    /// Whether the lines carry their names at their ends, in addition to the legend.
    /// </summary>
    private bool HasEndLabels => this.Spec.Series.Count is > 1 and <= MAX_LABELS_TOGETHER;

    #region Overrides of ChartOptionBuilder

    protected override JsonObject Tooltip()
    {
        var tooltip = base.Tooltip();
        tooltip["trigger"] = "axis";
        tooltip["axisPointer"] = new JsonObject
        {
            ["type"] = "line",
            ["lineStyle"] = new JsonObject { ["color"] = this.Theme.Baseline, ["width"] = 1 },
        };

        return tooltip;
    }

    protected override void AddChart(JsonObject option)
    {
        if (this.HasLegend)
            option["legend"] = this.Legend();

        var grid = Grid(this.Spec.Unit, this.Spec.XLabel, this.HasLegend);
        if (this.HasEndLabels)
            grid["right"] = END_LABEL_WIDTH + 16;

        //
        // A line starts at its first entry rather than in the middle of a band, as a bar does. With a
        // highlight, it keeps the bands, since the sun fills the band of its entry:
        //
        var isCategoryAxis = this.Spec.XAxis is ChatChartAxis.CATEGORY;
        var xAxis = this.EntryAxis();
        if (isCategoryAxis && this.HighlightIndex < 0)
            xAxis["boundaryGap"] = false;

        option["grid"] = grid;
        option["xAxis"] = xAxis;
        option["yAxis"] = this.ValueAxis(isVertical: true);

        var series = new JsonArray([..this.Spec.Series.Select(this.Line)]);
        if (this.HighlightIndex >= 0 && isCategoryAxis)
            series[0]!["markArea"] = this.SunBand("xAxis");

        option["series"] = series;
    }

    #endregion

    private JsonObject Line(ChatChartSeries series)
    {
        var line = new JsonObject
        {
            ["name"] = series.Name,
            ["type"] = "line",
            ["data"] = new JsonArray([..series.Data.Select((value, index) => this.Point(index, value))]),
            ["showSymbol"] = false,
            ["symbol"] = "circle",
            ["symbolSize"] = MARKER_SIZE,
            ["lineStyle"] = new JsonObject { ["width"] = LINE_WIDTH },
            ["itemStyle"] = new JsonObject { ["borderColor"] = this.Theme.Plot, ["borderWidth"] = MARK_GAP },
            ["emphasis"] = new JsonObject { ["focus"] = "series" },

            // Lines which end close to each other would write their names over each other:
            ["labelLayout"] = new JsonObject { ["moveOverlap"] = "shiftY" },
        };

        if (this.Spec.Type is ChatChartType.AREA)
            line["areaStyle"] = new JsonObject { ["opacity"] = AREA_OPACITY };

        if (this.HasEndLabels)
            line["endLabel"] = new JsonObject
            {
                ["show"] = true,
                ["formatter"] = "{a}",
                ["color"] = this.Theme.Text,
                ["fontSize"] = VALUE_LABEL_FONT_SIZE,
                ["distance"] = 8,
                ["width"] = END_LABEL_WIDTH,
                ["overflow"] = "truncate",
            };

        if (this.HighlightIndex >= 0)
            line["markPoint"] = this.HighlightedPoint(series.Data[this.HighlightIndex]);

        return line;
    }

    /// <summary>
    /// The highlighted entry of a line, which otherwise shows its points only on hover.
    /// </summary>
    private JsonObject HighlightedPoint(double value) => new()
    {
        ["silent"] = true,
        ["symbol"] = "circle",
        ["symbolSize"] = MARKER_SIZE,
        ["itemStyle"] = new JsonObject { ["borderColor"] = this.Theme.Plot, ["borderWidth"] = MARK_GAP },
        ["label"] = this.PointLabel(value, [..this.Spec.Series.Select(series => series.Data[this.HighlightIndex])]),
        ["data"] = new JsonArray(new JsonObject { ["coord"] = new JsonArray(this.XValue(this.HighlightIndex), value) }),
    };
}