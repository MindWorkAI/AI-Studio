using System.Globalization;
using System.Text.Json.Nodes;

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
/// </remarks>
public static class ChatChartOptions
{
    private const int AXIS_FONT_SIZE = 11;
    private const int LEGEND_FONT_SIZE = 13;
    private const int VALUE_LABEL_FONT_SIZE = 12;
    private const int MARK_RADIUS = 4;
    private const int LINE_WIDTH = 2;
    private const int MARKER_SIZE = 10;
    private const int MARK_GAP = 2;
    private const int MAX_TICKS = 4;
    private const double SUN_OPACITY = 0.28;
    private const double AREA_OPACITY = 0.16;
    private const int MAX_END_LABELS = 4;
    private const int HEATMAP_ROW_HEIGHT = 32;
    private const int HEATMAP_SCALE_WIDTH = 160;
    private const int HEATMAP_SCALE_HEIGHT = 10;
    private const int HEATMAP_SCALE_SPACE = 44;
    private const int HEATMAP_FRAME_WIDTH = 3;

    /// <summary>
    /// The width in pixels which the columns of a heatmap have together, even in a narrow window.
    /// </summary>
    private const int HEATMAP_COLUMNS_WIDTH = 480;

    /// <summary>
    /// The width in pixels of a digit in a cell of a heatmap, and of the space around a value.
    /// </summary>
    private const int HEATMAP_DIGIT_WIDTH = 7;

    /// <summary>
    /// The width in pixels from which on the name of a row gets shortened, so that it leaves space for the plot.
    /// </summary>
    private const int ROW_NAME_WIDTH = 220;

    /// <summary>
    /// From this step of the sequential scale on, a cell of a heatmap is dark enough for light text.
    /// </summary>
    private const int FIRST_DARK_STEP = 5;

    /// <summary>
    /// Whether the chart is drawn with ECharts. A KPI chart shows its figures as tiles instead.
    /// </summary>
    public static bool UsesECharts(ChatChartSpec spec) => spec.Type is not ChatChartType.KPI;

    /// <summary>
    /// The height of the plot in pixels, which grows with the number of rows where a chart has them.
    /// </summary>
    public static int PlotHeight(ChatChartSpec spec) => spec.Type switch
    {
        ChatChartType.HBAR => Math.Clamp(80 + 32 * spec.X.Count, 240, 720),
        ChatChartType.DONUT => 300,
        ChatChartType.HEATMAP => 80 + HEATMAP_SCALE_SPACE + HEATMAP_ROW_HEIGHT * spec.Series.Count,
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
        var option = new JsonObject
        {
            ["backgroundColor"] = "transparent",
            ["animationDuration"] = 300,
            ["useUTC"] = true,
            ["color"] = Strings(theme.Series),
            ["textStyle"] = new JsonObject
            {
                ["fontFamily"] = ChatChartTheme.FONT_FAMILY,
                ["color"] = theme.Text,
            },
            ["aria"] = new JsonObject
            {
                ["enabled"] = true,
                ["label"] = new JsonObject { ["description"] = spec.Title },
            },
            ["tooltip"] = Tooltip(spec, theme),
        };

        if (spec.Series.Count > 1 && spec.Type is not ChatChartType.DONUT and not ChatChartType.HEATMAP)
            option["legend"] = Legend(spec.Series.Select(series => series.Name), theme);

        switch (spec.Type)
        {
            case ChatChartType.KPI:
                throw new ArgumentException("A KPI chart is not drawn with ECharts, see UsesECharts.", nameof(spec));

            case ChatChartType.DONUT:
                BuildDonut(spec, theme, culture, option);
                break;

            case ChatChartType.SCATTER:
                BuildScatter(spec, theme, option);
                break;

            case ChatChartType.HEATMAP:
                BuildHeatmap(spec, theme, culture, option);
                break;

            default:
                BuildCartesian(spec, theme, culture, option);
                break;
        }

        return option;
    }

    private static JsonObject Tooltip(ChatChartSpec spec, ChatChartTheme theme)
    {
        var showsLines = spec.Type is ChatChartType.LINE or ChatChartType.AREA;

        // The tooltip of a single bar names its category, but not its time. The one of the axis has a heading:
        var showsAxis = showsLines || spec is { Type: ChatChartType.BAR or ChatChartType.STACKED, XAxis: ChatChartAxis.TIME };
        var tooltip = new JsonObject
        {
            ["trigger"] = showsAxis ? "axis" : "item",
            ["backgroundColor"] = theme.Forest,
            ["borderWidth"] = 0,
            ["padding"] = new JsonArray(8, 12),
            ["textStyle"] = new JsonObject
            {
                ["color"] = theme.PaperInk,
                ["fontFamily"] = ChatChartTheme.FONT_FAMILY,
                ["fontSize"] = VALUE_LABEL_FONT_SIZE,
            },
            ["extraCssText"] = "border-radius: 8px; box-shadow: none;",
        };

        if (showsAxis)
            tooltip["axisPointer"] = new JsonObject
            {
                ["type"] = showsLines ? "line" : "none",
                ["lineStyle"] = new JsonObject { ["color"] = theme.Baseline, ["width"] = 1 },
            };

        return tooltip;
    }

    private static JsonObject Legend(IEnumerable<string> names, ChatChartTheme theme) => new()
    {
        ["top"] = 0,
        ["left"] = 0,
        ["icon"] = "roundRect",
        ["itemWidth"] = 10,
        ["itemHeight"] = 10,
        ["itemGap"] = 16,
        ["data"] = Strings(names),
        ["textStyle"] = new JsonObject { ["color"] = theme.Text, ["fontSize"] = LEGEND_FONT_SIZE },
    };

    private static JsonObject Grid(ChatChartSpec spec, bool hasLegend, bool hasEndLabels) => new()
    {
        ["left"] = 4,
        ["right"] = hasEndLabels ? 96 : 16,
        ["top"] = hasLegend ? 40 : 16,
        ["bottom"] = spec.XLabel is null ? 8 : 28,
        ["containLabel"] = true,
    };

    private static JsonObject CategoryAxis(IEnumerable<string> categories, string? name, ChatChartTheme theme, bool isVertical) => new()
    {
        ["type"] = "category",
        ["data"] = Strings(categories),
        ["inverse"] = isVertical,
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject { ["show"] = !isVertical, ["lineStyle"] = new JsonObject { ["color"] = theme.Baseline } },
        ["axisLabel"] = isVertical ? RowLabel(theme) : AxisLabel(theme),
        ["name"] = name,
        ["nameLocation"] = "middle",
        ["nameGap"] = isVertical ? 0 : 28,
        ["nameTextStyle"] = AxisName(theme),
    };

    private static JsonObject ValueAxis(ChatChartTheme theme, string? name, bool isHorizontal = false) => new()
    {
        ["type"] = "value",
        ["splitNumber"] = MAX_TICKS,
        ["axisLine"] = new JsonObject { ["show"] = false },
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLabel"] = AxisLabel(theme),
        ["splitLine"] = new JsonObject { ["lineStyle"] = new JsonObject { ["color"] = theme.Grid, ["width"] = 1 } },
        ["name"] = name,
        ["nameLocation"] = isHorizontal ? "middle" : "end",
        ["nameGap"] = isHorizontal ? 28 : 12,
        ["nameTextStyle"] = AxisName(theme),
    };

    private static JsonObject AxisLabel(ChatChartTheme theme) => new()
    {
        ["color"] = theme.Muted,
        ["fontSize"] = AXIS_FONT_SIZE,
        ["hideOverlap"] = true,
    };

    /// <summary>
    /// The label of a row, whose name may be long: the tooltip and the table show it in full.
    /// </summary>
    private static JsonObject RowLabel(ChatChartTheme theme)
    {
        var label = AxisLabel(theme);
        label["width"] = ROW_NAME_WIDTH;
        label["overflow"] = "truncate";
        return label;
    }

    private static JsonObject AxisName(ChatChartTheme theme) => new()
    {
        ["color"] = theme.Muted,
        ["fontSize"] = AXIS_FONT_SIZE,
        ["align"] = "left",
    };

    private static void BuildCartesian(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture, JsonObject option)
    {
        var isHorizontal = spec.Type is ChatChartType.HBAR;
        var isLine = spec.Type is ChatChartType.LINE or ChatChartType.AREA;
        var hasEndLabels = isLine && spec.Series.Count is > 1 and <= MAX_END_LABELS;
        var hasLegend = option.ContainsKey("legend");
        option["grid"] = Grid(spec, hasLegend, hasEndLabels);

        JsonObject xAxis = spec.XAxis switch
        {
            ChatChartAxis.TIME => TimeOrNumberAxis("time", spec, theme),
            ChatChartAxis.NUMBER => TimeOrNumberAxis("value", spec, theme),
            _ => CategoryAxis(spec.X, spec.XLabel, theme, isVertical: isHorizontal),
        };

        //
        // A line starts at its first entry rather than in the middle of a band, as a bar does. With a
        // highlight, it keeps the bands, since the sun fills the band of its entry:
        //
        if (isLine && spec.XAxis is ChatChartAxis.CATEGORY && spec.Highlight is null)
            xAxis["boundaryGap"] = false;

        var valueAxis = ValueAxis(theme, spec.Unit, isHorizontal);
        option["xAxis"] = isHorizontal ? valueAxis : xAxis;
        option["yAxis"] = isHorizontal ? xAxis : valueAxis;

        var highlightIndex = spec.Highlight is null ? -1 : spec.X.IndexOf(spec.Highlight);
        var times = spec.XAxis is ChatChartAxis.TIME ? ChatChartTimeFormat.WrittenTimes(spec.X) : [];
        var series = new JsonArray();
        for (var i = 0; i < spec.Series.Count; i++)
        {
            var isTopOfStack = spec.Type is ChatChartType.STACKED && i == spec.Series.Count - 1;
            var entry = new JsonObject
            {
                ["name"] = spec.Series[i].Name,
                ["type"] = isLine ? "line" : "bar",
                ["data"] = SeriesData(spec, spec.Series[i], times, highlightIndex, isHorizontal, theme, culture),
            };

            if (isLine)
                StyleLine(entry, spec, theme, hasEndLabels);
            else
                StyleBar(entry, spec, theme, isHorizontal, isTopOfStack);

            series.Add(entry);
        }

        if (highlightIndex >= 0 && spec.XAxis is ChatChartAxis.CATEGORY && series.Count > 0)
            series[0]!["markArea"] = SunBand(spec.Highlight!, isHorizontal, theme);

        option["series"] = series;
    }

    private static JsonObject TimeOrNumberAxis(string type, ChatChartSpec spec, ChatChartTheme theme) => new()
    {
        ["type"] = type,
        ["splitNumber"] = MAX_TICKS,
        ["scale"] = type is "value",
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject { ["lineStyle"] = new JsonObject { ["color"] = theme.Baseline } },
        ["axisLabel"] = AxisLabel(theme),
        ["splitLine"] = new JsonObject { ["show"] = false },
        ["name"] = spec.XLabel,
        ["nameLocation"] = "middle",
        ["nameGap"] = 28,
        ["nameTextStyle"] = AxisName(theme),
    };

    /// <summary>
    /// The data of one series: plain values on a category axis, pairs on a time or number axis, and the
    /// highlighted entry with its direct label, the only one of the chart.
    /// </summary>
    private static JsonArray SeriesData(ChatChartSpec spec, ChatChartSeries series, IReadOnlyList<DateTime> times, int highlightIndex, bool isHorizontal, ChatChartTheme theme, CultureInfo culture)
    {
        var data = new JsonArray();
        for (var i = 0; i < series.Data.Count; i++)
        {
            JsonNode value = spec.XAxis switch
            {
                ChatChartAxis.TIME => new JsonArray(ChatChartTimeFormat.ForECharts(times[i]), series.Data[i]),
                ChatChartAxis.NUMBER => new JsonArray(ChatChartValidator.TryReadNumber(spec.X[i], out var number) ? number : 0, series.Data[i]),
                _ => JsonValue.Create(series.Data[i]),
            };

            if (i != highlightIndex || spec.Type is ChatChartType.STACKED)
            {
                data.Add(value);
                continue;
            }

            data.Add(new JsonObject
            {
                ["value"] = value,
                ["label"] = new JsonObject
                {
                    ["show"] = true,
                    ["position"] = isHorizontal ? "right" : "top",
                    ["formatter"] = ChatChartNumberFormat.Display(series.Data[i], culture),
                    ["color"] = theme.Ink,
                    ["fontSize"] = VALUE_LABEL_FONT_SIZE,
                    ["fontWeight"] = 500,
                },
            });
        }

        return data;
    }

    private static void StyleBar(JsonObject entry, ChatChartSpec spec, ChatChartTheme theme, bool isHorizontal, bool isTopOfStack)
    {
        var isStacked = spec.Type is ChatChartType.STACKED;
        var roundsEnd = !isStacked || isTopOfStack;
        var radius = isHorizontal
            ? new JsonArray(0, Radius(roundsEnd), Radius(roundsEnd), 0)
            : new JsonArray(Radius(roundsEnd), Radius(roundsEnd), 0, 0);

        entry["barMaxWidth"] = 48;
        entry["barGap"] = "8%";
        entry["barCategoryGap"] = "32%";
        entry["itemStyle"] = new JsonObject
        {
            ["borderRadius"] = radius,
            ["borderColor"] = theme.Plot,

            // A border of half the gap on each mark leaves the full gap between two stacked marks:
            ["borderWidth"] = isStacked ? MARK_GAP / 2 : 0,
        };

        entry["emphasis"] = new JsonObject { ["focus"] = "series" };
        if (isStacked)
            entry["stack"] = "total";
    }

    private static int Radius(bool rounds) => rounds ? MARK_RADIUS : 0;

    private static void StyleLine(JsonObject entry, ChatChartSpec spec, ChatChartTheme theme, bool hasEndLabels)
    {
        entry["showSymbol"] = false;
        entry["symbol"] = "circle";
        entry["symbolSize"] = MARKER_SIZE;
        entry["lineStyle"] = new JsonObject { ["width"] = LINE_WIDTH };
        entry["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP };
        entry["emphasis"] = new JsonObject { ["focus"] = "series" };
        if (spec.Type is ChatChartType.AREA)
            entry["areaStyle"] = new JsonObject { ["opacity"] = AREA_OPACITY };

        if (hasEndLabels)
            entry["endLabel"] = new JsonObject
            {
                ["show"] = true,
                ["formatter"] = "{a}",
                ["color"] = theme.Text,
                ["fontSize"] = VALUE_LABEL_FONT_SIZE,
                ["distance"] = 8,
            };
    }

    private static JsonObject SunBand(string entry, bool isHorizontal, ChatChartTheme theme)
    {
        var axis = isHorizontal ? "yAxis" : "xAxis";
        return new JsonObject
        {
            ["silent"] = true,
            ["itemStyle"] = new JsonObject { ["color"] = theme.Sun, ["opacity"] = SUN_OPACITY },
            ["data"] = new JsonArray(new JsonArray(new JsonObject { [axis] = entry }, new JsonObject { [axis] = entry })),
        };
    }

    private static void BuildDonut(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture, JsonObject option)
    {
        var data = new JsonArray();
        var values = spec.Series[0].Data;
        var total = values.Sum();
        for (var i = 0; i < spec.X.Count; i++)
        {
            var isHighlight = string.Equals(spec.X[i], spec.Highlight, StringComparison.Ordinal);
            data.Add(new JsonObject
            {
                ["name"] = spec.X[i],
                ["value"] = values[i],
                ["selected"] = isHighlight,
                ["label"] = new JsonObject { ["formatter"] = $"{{b}}\n{ChatChartNumberFormat.DisplayPercentage(values[i] / total, culture)}" },
            });
        }

        option["series"] = new JsonArray(new JsonObject
        {
            ["name"] = spec.Series[0].Name,
            ["type"] = "pie",
            ["radius"] = new JsonArray("52%", "78%"),
            ["center"] = new JsonArray("50%", "52%"),
            ["selectedMode"] = spec.Highlight is null ? false : "single",
            ["selectedOffset"] = 6,
            ["avoidLabelOverlap"] = true,
            ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP, ["borderRadius"] = MARK_RADIUS },
            ["label"] = new JsonObject
            {
                ["show"] = true,
                ["color"] = theme.Text,
                ["fontSize"] = VALUE_LABEL_FONT_SIZE,
            },
            ["labelLine"] = new JsonObject { ["lineStyle"] = new JsonObject { ["color"] = theme.Baseline } },
            ["data"] = data,
        });
    }

    private static void BuildScatter(ChatChartSpec spec, ChatChartTheme theme, JsonObject option)
    {
        option["grid"] = Grid(spec, option.ContainsKey("legend"), hasEndLabels: false);
        option["xAxis"] = TimeOrNumberAxis("value", spec, theme);
        option["yAxis"] = ValueAxis(theme, spec.Unit);

        var series = new JsonArray();
        foreach (var entry in spec.Series)
        {
            var data = new JsonArray();
            for (var i = 0; i < entry.Data.Count; i++)
                data.Add(new JsonArray(ChatChartValidator.TryReadNumber(spec.X[i], out var number) ? number : 0, entry.Data[i]));

            series.Add(new JsonObject
            {
                ["name"] = entry.Name,
                ["type"] = "scatter",

                // Without these, the tooltip of a point leaves out its place on the x axis:
                ["dimensions"] = new JsonArray(spec.XLabel ?? "x", spec.Unit ?? "y"),
                ["encode"] = new JsonObject { ["x"] = 0, ["y"] = 1, ["tooltip"] = new JsonArray(0, 1) },
                ["symbolSize"] = MARKER_SIZE,
                ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP },
                ["emphasis"] = new JsonObject { ["focus"] = "series" },
                ["data"] = data,
            });
        }

        option["series"] = series;
    }

    /// <summary>
    /// Builds a heatmap, with one ECharts series per row, so that the tooltip of a cell names its row.
    /// </summary>
    private static void BuildHeatmap(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture, JsonObject option)
    {
        var values = spec.Series.SelectMany(row => row.Data).ToList();
        var min = values.Min();
        var max = values.Max();

        var grid = Grid(spec, hasLegend: false, hasEndLabels: false);
        grid["bottom"] = (spec.XLabel is null ? 8 : 28) + HEATMAP_SCALE_SPACE;
        option["grid"] = grid;

        var highlightIndex = spec.Highlight is null ? -1 : spec.X.IndexOf(spec.Highlight);
        var categories = spec.XAxis is ChatChartAxis.TIME ? ChatChartTimeFormat.AsCategories(spec.X, culture) : spec.X;
        var xAxis = CategoryAxis(categories, spec.XLabel, theme, isVertical: false);
        if (highlightIndex >= 0)
            xAxis["data"]![highlightIndex] = new JsonObject
            {
                ["value"] = categories[highlightIndex],
                ["textStyle"] = new JsonObject { ["color"] = theme.Ink, ["fontWeight"] = 500 },
            };

        option["xAxis"] = xAxis;
        option["yAxis"] = new JsonObject
        {
            ["type"] = "category",
            ["data"] = Strings(spec.Series.Select(row => row.Name)),

            // The first row stands on top, as in the table:
            ["inverse"] = true,
            ["axisTick"] = new JsonObject { ["show"] = false },
            ["axisLine"] = new JsonObject { ["show"] = false },
            ["axisLabel"] = RowLabel(theme),
        };

        option["visualMap"] = new JsonObject
        {
            // Without a difference between the values, there is no scale to show:
            ["show"] = max > min,
            ["type"] = "continuous",
            ["min"] = min,
            ["max"] = max,
            ["inRange"] = new JsonObject { ["color"] = Strings(theme.Sequential) },
            ["orient"] = "horizontal",
            ["left"] = "center",
            ["bottom"] = 0,
            ["itemWidth"] = HEATMAP_SCALE_HEIGHT,
            ["itemHeight"] = HEATMAP_SCALE_WIDTH,

            // ECharts expects the text at the end of the scale first:
            ["text"] = new JsonArray(ChatChartNumberFormat.Display(max, culture), ChatChartNumberFormat.Display(min, culture)),
            ["textStyle"] = new JsonObject { ["color"] = theme.Muted, ["fontSize"] = AXIS_FONT_SIZE },
        };

        //
        // ECharts draws a value even when it is wider than its cell. In a heatmap with many columns, only the
        // colors and the tooltip tell the values:
        //
        var valueWidth = (values.Max(value => ChatChartNumberFormat.Display(value, culture).Length) + 1) * HEATMAP_DIGIT_WIDTH;
        var showsValues = valueWidth * spec.X.Count <= HEATMAP_COLUMNS_WIDTH;

        var series = new JsonArray();
        for (var row = 0; row < spec.Series.Count; row++)
        {
            var data = new JsonArray();
            for (var column = 0; column < spec.X.Count; column++)
            {
                var value = spec.Series[row].Data[column];
                var cell = new JsonObject
                {
                    ["value"] = new JsonArray(column, row, value),
                    ["label"] = new JsonObject { ["color"] = CellTextColor(value, min, max, theme), ["formatter"] = ChatChartNumberFormat.Display(value, culture) },
                };

                // A band of sun, as other charts have it, would hide behind the cells:
                if (column == highlightIndex)
                    cell["itemStyle"] = new JsonObject { ["borderColor"] = theme.Sun, ["borderWidth"] = HEATMAP_FRAME_WIDTH };

                data.Add(cell);
            }

            series.Add(new JsonObject
            {
                ["name"] = spec.Series[row].Name,
                ["type"] = "heatmap",
                ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP / 2, ["borderRadius"] = MARK_GAP },
                ["label"] = new JsonObject { ["show"] = showsValues, ["fontSize"] = VALUE_LABEL_FONT_SIZE, ["fontWeight"] = 500 },
                ["labelLayout"] = new JsonObject { ["hideOverlap"] = true },
                ["data"] = data,
            });
        }

        option["series"] = series;
    }

    /// <summary>
    /// The color of the text in a cell, which stays readable on the color which the scale gives the cell.
    /// </summary>
    private static string CellTextColor(double value, double min, double max, ChatChartTheme theme)
    {
        // The scale shows its middle when all values are the same:
        var position = max > min ? (value - min) / (max - min) : 0.5;
        return position * (theme.Sequential.Count - 1) >= FIRST_DARK_STEP ? ChatChartTheme.TEXT_ON_DARK_CELL : ChatChartTheme.TEXT_ON_LIGHT_CELL;
    }

    private static JsonArray Strings(IEnumerable<string> values) => new([..values.Select(value => (JsonNode?)JsonValue.Create(value))]);
}