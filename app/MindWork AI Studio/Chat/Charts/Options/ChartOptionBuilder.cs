using System.Globalization;
using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts.Options;

/// <summary>
/// Builds the ECharts option of one chart. There is one derived class per family of charts; this one holds what
/// they share: the frame of the option, the axes, the legend, and the labels.
/// </summary>
/// <param name="spec">A spec which passed ChatChartValidator.</param>
/// <param name="theme">The colors for the light or the dark app.</param>
/// <param name="culture">The culture of the language of the app.</param>
public abstract class ChartOptionBuilder(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture)
{
    protected const int AXIS_FONT_SIZE = 11;
    protected const int VALUE_LABEL_FONT_SIZE = 12;
    protected const int MARK_RADIUS = 4;
    protected const int MARK_GAP = 2;
    protected const int MARKER_SIZE = 10;

    /// <summary>
    /// Up to this number of lines or points, their labels stand next to each other. More of them would overlap.
    /// </summary>
    protected const int MAX_LABELS_TOGETHER = 4;

    private const int LEGEND_FONT_SIZE = 13;
    private const int MAX_TICKS = 4;
    private const int LABEL_HALO_WIDTH = 3;
    private const double SUN_OPACITY = 0.28;

    /// <summary>
    /// The width in pixels from which on the name of a row gets shortened, so that it leaves space for the plot.
    /// </summary>
    private const int ROW_NAME_WIDTH = 220;

    private readonly IReadOnlyList<DateTime> times = spec.XAxis is ChatChartAxis.TIME ? ChatChartTimeFormat.WrittenTimes(spec.X) : [];

    protected ChatChartSpec Spec { get; } = spec;

    protected ChatChartTheme Theme { get; } = theme;

    protected CultureInfo Culture { get; } = culture;

    /// <summary>
    /// The index of the highlighted entry of the x axis, or -1 without a highlight.
    /// </summary>
    protected int HighlightIndex { get; } = spec.Highlight is null ? -1 : spec.X.IndexOf(spec.Highlight);

    /// <summary>
    /// Whether the chart names its series in a legend, which a single one does not need.
    /// </summary>
    protected bool HasLegend => this.Spec.Series.Count > 1;

    public JsonObject Build()
    {
        var option = new JsonObject
        {
            ["backgroundColor"] = "transparent",
            ["animationDuration"] = 300,
            ["useUTC"] = true,
            ["color"] = Strings(this.Theme.Series),
            ["textStyle"] = new JsonObject
            {
                ["fontFamily"] = ChatChartTheme.FONT_FAMILY,
                ["color"] = this.Theme.Text,
            },
            ["aria"] = new JsonObject
            {
                ["enabled"] = true,
                ["label"] = new JsonObject { ["description"] = this.Spec.Title },
            },
            ["tooltip"] = this.Tooltip(),
        };

        this.AddChart(option);
        return option;
    }

    /// <summary>
    /// Adds the axes and the series of the chart to its option.
    /// </summary>
    protected abstract void AddChart(JsonObject option);

    protected virtual JsonObject Tooltip() => new()
    {
        ["trigger"] = "item",
        ["backgroundColor"] = this.Theme.Forest,
        ["borderWidth"] = 0,
        ["padding"] = new JsonArray(8, 12),
        ["textStyle"] = new JsonObject
        {
            ["color"] = this.Theme.PaperInk,
            ["fontFamily"] = ChatChartTheme.FONT_FAMILY,
            ["fontSize"] = VALUE_LABEL_FONT_SIZE,
        },
        ["extraCssText"] = "border-radius: 8px; box-shadow: none;",
    };

    protected JsonObject Legend() => new()
    {
        // One line, through which the reader pages when the names need more space than there is:
        ["type"] = "scroll",
        ["pageIconColor"] = this.Theme.Text,
        ["pageIconInactiveColor"] = this.Theme.Baseline,
        ["pageTextStyle"] = new JsonObject { ["color"] = this.Theme.Muted },
        ["top"] = 0,
        ["left"] = 0,
        ["icon"] = "roundRect",
        ["itemWidth"] = 10,
        ["itemHeight"] = 10,
        ["itemGap"] = 16,
        ["data"] = Strings(this.Spec.Series.Select(series => series.Name)),
        ["textStyle"] = new JsonObject { ["color"] = this.Theme.Text, ["fontSize"] = LEGEND_FONT_SIZE },
    };

    /// <summary>
    /// The place of the plot, which leaves space for everything around it.
    /// </summary>
    /// <param name="nameAbove">The name of the vertical axis, which stands above it, or null.</param>
    /// <param name="nameBelow">The name of the horizontal axis, which stands below it, or null.</param>
    /// <param name="hasLegend">Whether there is a legend above the plot.</param>
    protected static JsonObject Grid(string? nameAbove, string? nameBelow, bool hasLegend) => new()
    {
        ["left"] = 4,
        ["right"] = 16,
        ["top"] = (hasLegend ? 40 : 16) + (nameAbove is null ? 0 : 16),
        ["bottom"] = nameBelow is null ? 8 : 28,
        ["containLabel"] = true,
    };

    /// <summary>
    /// The horizontal axis with the entries of the chart.
    /// </summary>
    protected JsonObject EntryAxis() => this.Spec.XAxis switch
    {
        ChatChartAxis.TIME => this.TimeOrNumberAxis("time"),
        ChatChartAxis.NUMBER => this.TimeOrNumberAxis("value"),
        _ => this.CategoryAxis(this.Spec.X, isVertical: false),
    };

    protected JsonObject CategoryAxis(IEnumerable<string> categories, bool isVertical) => new()
    {
        ["type"] = "category",
        ["data"] = Strings(categories),
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject
        {
            ["show"] = !isVertical,

            // With negative values, the name of a vertical axis would otherwise move with the zero into the plot:
            ["onZero"] = !isVertical,
            ["lineStyle"] = new JsonObject { ["color"] = this.Theme.Baseline },
        },
        ["axisLabel"] = isVertical ? this.RowLabel() : this.AxisLabel(),
        ["name"] = this.Spec.XLabel,
        ["nameLocation"] = isVertical ? "end" : "middle",
        ["nameGap"] = isVertical ? 12 : 28,
        ["nameTextStyle"] = this.AxisName(isVertical),
    };

    protected JsonObject ValueAxis(bool isVertical) => new()
    {
        ["type"] = "value",
        ["splitNumber"] = MAX_TICKS,
        ["axisLine"] = new JsonObject { ["show"] = false },
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLabel"] = this.AxisLabel(),
        ["splitLine"] = new JsonObject { ["lineStyle"] = new JsonObject { ["color"] = this.Theme.Grid, ["width"] = 1 } },
        ["name"] = this.Spec.Unit,
        ["nameLocation"] = isVertical ? "end" : "middle",
        ["nameGap"] = isVertical ? 12 : 28,
        ["nameTextStyle"] = this.AxisName(isVertical),
    };

    /// <summary>
    /// The label of a row, whose name may be long: the tooltip and the table show it in full.
    /// </summary>
    protected JsonObject RowLabel()
    {
        var label = this.AxisLabel();
        label["width"] = ROW_NAME_WIDTH;
        label["overflow"] = "truncate";
        return label;
    }

    /// <summary>
    /// The value which stands directly at the highlighted entry.
    /// </summary>
    protected JsonObject ValueLabel(double value, string position) => new()
    {
        ["show"] = true,
        ["position"] = position,
        ["formatter"] = this.Display(value),
        ["color"] = this.Theme.Ink,
        ["fontSize"] = VALUE_LABEL_FONT_SIZE,
        ["fontWeight"] = 500,

        // A halo keeps the value readable above a neighboring bar or a line:
        ["textBorderColor"] = this.Theme.Plot,
        ["textBorderWidth"] = LABEL_HALO_WIDTH,
    };

    /// <summary>
    /// The value which stands directly at a highlighted point. Points above each other share their place on the x
    /// axis, so that their values stand above the highest, below the lowest, and beside every other one.
    /// </summary>
    /// <param name="value">The value of the point.</param>
    /// <param name="together">The values of all highlighted points, including this one.</param>
    protected JsonObject PointLabel(double value, IReadOnlyList<double> together)
    {
        if (together.Count > MAX_LABELS_TOGETHER)
            return new JsonObject { ["show"] = false };

        var position = value >= together.Max() ? "top" : value <= together.Min() ? "bottom" : "right";
        return this.ValueLabel(value, position);
    }

    /// <summary>
    /// The highlight behind a category: a band of sun, which belongs to one series of the chart.
    /// </summary>
    /// <param name="axis">The option of the axis with the categories, i.e., xAxis or yAxis.</param>
    protected JsonObject SunBand(string axis) => new()
    {
        ["silent"] = true,
        ["itemStyle"] = new JsonObject { ["color"] = this.Theme.Sun, ["opacity"] = SUN_OPACITY },
        ["data"] = new JsonArray(new JsonArray(new JsonObject { [axis] = this.Spec.Highlight }, new JsonObject { [axis] = this.Spec.Highlight })),
    };

    /// <summary>
    /// The value of an entry, as ECharts reads it: alone on a category axis, and with its place on any other axis.
    /// </summary>
    protected JsonNode Point(int index, double value) => this.Spec.XAxis is ChatChartAxis.CATEGORY ? JsonValue.Create(value) : new JsonArray(this.XValue(index), value);

    /// <summary>
    /// Where an entry stands on the x axis, as ECharts reads it.
    /// </summary>
    protected JsonNode XValue(int index) => this.Spec.XAxis switch
    {
        ChatChartAxis.TIME => ChatChartTimeFormat.ForECharts(this.times[index]),
        ChatChartAxis.NUMBER => ChatChartValidator.TryReadNumber(this.Spec.X[index], out var number) ? number : 0,
        _ => this.Spec.X[index],
    };

    protected string Display(double value) => ChatChartNumberFormat.Display(value, this.Culture);

    protected static JsonArray Strings(IEnumerable<string> values) => new([..values.Select(value => (JsonNode?)JsonValue.Create(value))]);

    private JsonObject TimeOrNumberAxis(string type) => new()
    {
        ["type"] = type,
        ["splitNumber"] = MAX_TICKS,
        ["scale"] = type is "value",
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject { ["lineStyle"] = new JsonObject { ["color"] = this.Theme.Baseline } },
        ["axisLabel"] = this.AxisLabel(),
        ["splitLine"] = new JsonObject { ["show"] = false },
        ["name"] = this.Spec.XLabel,
        ["nameLocation"] = "middle",
        ["nameGap"] = 28,
        ["nameTextStyle"] = this.AxisName(isVertical: false),
    };

    private JsonObject AxisLabel() => new()
    {
        ["color"] = this.Theme.Muted,
        ["fontSize"] = AXIS_FONT_SIZE,
        ["hideOverlap"] = true,
    };

    /// <summary>
    /// The name of an axis: below the middle of a horizontal one, and above a vertical one, where it begins at the axis.
    /// </summary>
    private JsonObject AxisName(bool isVertical) => new()
    {
        ["color"] = this.Theme.Muted,
        ["fontSize"] = AXIS_FONT_SIZE,
        ["align"] = isVertical ? "left" : "center",
    };
}