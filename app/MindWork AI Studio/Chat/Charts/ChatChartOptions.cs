using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts;

/// <summary>
/// Turns a chart spec into an ECharts option, styled after the chart design system.
/// </summary>
/// <remarks>
/// The option is plain JSON, without functions, so that it can travel to the browser as it is: labels use
/// the templates of ECharts, such as {b}. A KPI chart needs no ECharts and gets no option, see
/// <see cref="UsesECharts"/>. The rules of the design system shape the option: hairline grid, no left axis
/// line, at most five ticks, bars rounded only at their data end, lines of 2 px with markers only on hover,
/// a legend above the plot from two series on, and the highlight as a band of sun behind its entry.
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
    private const int MAX_HEATMAP_CELL_LABELS = 60;

    /// <summary>
    /// Whether the chart is drawn with ECharts; a KPI chart shows its figures as tiles instead.
    /// </summary>
    public static bool UsesECharts(ChatChartSpec spec) => spec.Type is not ChatChartType.KPI;

    /// <summary>
    /// The height of the plot in pixels, which grows with the number of rows where a chart has them.
    /// </summary>
    public static int PlotHeight(ChatChartSpec spec) => spec.Type switch
    {
        ChatChartType.HBAR => Math.Clamp(80 + 32 * spec.X.Count, 240, 720),
        ChatChartType.HEATMAP => Math.Clamp(110 + 28 * spec.Series.Count, 240, 720),
        ChatChartType.DONUT => 300,
        _ => 320,
    };

    /// <summary>
    /// Builds the ECharts option of a chart.
    /// </summary>
    /// <param name="spec">A spec which passed ChatChartValidator.</param>
    /// <param name="theme">The colors for the light or the dark app.</param>
    public static JsonObject Build(ChatChartSpec spec, ChatChartTheme theme)
    {
        var option = new JsonObject
        {
            ["backgroundColor"] = "transparent",
            ["animationDuration"] = 300,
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

        if (spec.Series.Count > 1 && spec.Type is not ChatChartType.HEATMAP and not ChatChartType.DONUT)
            option["legend"] = Legend(spec.Series.Select(series => series.Name), theme);

        switch (spec.Type)
        {
            case ChatChartType.DONUT:
                BuildDonut(spec, theme, option);
                break;

            case ChatChartType.HEATMAP:
                BuildHeatmap(spec, theme, option);
                break;

            case ChatChartType.SCATTER:
                BuildScatter(spec, theme, option);
                break;

            default:
                BuildCartesian(spec, theme, option);
                break;
        }

        return option;
    }

    private static JsonObject Tooltip(ChatChartSpec spec, ChatChartTheme theme)
    {
        var showsLines = spec.Type is ChatChartType.LINE or ChatChartType.AREA;
        var tooltip = new JsonObject
        {
            ["trigger"] = showsLines ? "axis" : "item",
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

        if (showsLines)
            tooltip["axisPointer"] = new JsonObject
            {
                ["type"] = "line",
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

    private static JsonObject CategoryAxis(ChatChartSpec spec, ChatChartTheme theme, bool isVertical) => new()
    {
        ["type"] = "category",
        ["data"] = Strings(spec.X),
        ["inverse"] = isVertical,
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject { ["show"] = !isVertical, ["lineStyle"] = new JsonObject { ["color"] = theme.Baseline } },
        ["axisLabel"] = AxisLabel(theme),
        ["name"] = spec.XLabel,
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

    private static JsonObject AxisName(ChatChartTheme theme) => new()
    {
        ["color"] = theme.Muted,
        ["fontSize"] = AXIS_FONT_SIZE,
        ["align"] = "left",
    };

    private static void BuildCartesian(ChatChartSpec spec, ChatChartTheme theme, JsonObject option)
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
            _ => CategoryAxis(spec, theme, isVertical: isHorizontal),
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
        var series = new JsonArray();
        for (var i = 0; i < spec.Series.Count; i++)
        {
            var isTopOfStack = spec.Type is ChatChartType.STACKED && i == spec.Series.Count - 1;
            var entry = new JsonObject
            {
                ["name"] = spec.Series[i].Name,
                ["type"] = isLine ? "line" : "bar",
                ["data"] = SeriesData(spec, spec.Series[i], highlightIndex, isHorizontal, theme),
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
    private static JsonArray SeriesData(ChatChartSpec spec, ChatChartSeries series, int highlightIndex, bool isHorizontal, ChatChartTheme theme)
    {
        var data = new JsonArray();
        for (var i = 0; i < series.Data.Count; i++)
        {
            JsonNode value = spec.XAxis switch
            {
                ChatChartAxis.TIME => new JsonArray(spec.X[i], series.Data[i]),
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

    private static void BuildDonut(ChatChartSpec spec, ChatChartTheme theme, JsonObject option)
    {
        var data = new JsonArray();
        var values = spec.Series[0].Data;
        for (var i = 0; i < spec.X.Count; i++)
        {
            var isHighlight = string.Equals(spec.X[i], spec.Highlight, StringComparison.Ordinal);
            data.Add(new JsonObject
            {
                ["name"] = spec.X[i],
                ["value"] = values[i],
                ["selected"] = isHighlight,
            });
        }

        option["series"] = new JsonArray(new JsonObject
        {
            ["name"] = spec.Series[0].Name,
            ["type"] = "pie",
            ["radius"] = new JsonArray("52%", "78%"),
            ["center"] = new JsonArray("50%", "52%"),
            ["selectedMode"] = spec.Highlight is null ? (JsonNode)false : "single",
            ["selectedOffset"] = 6,
            ["avoidLabelOverlap"] = true,
            ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP, ["borderRadius"] = MARK_RADIUS },
            ["label"] = new JsonObject
            {
                ["show"] = true,
                ["formatter"] = "{b}\n{d} %",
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
                ["symbolSize"] = MARKER_SIZE,
                ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP },
                ["emphasis"] = new JsonObject { ["focus"] = "series" },
                ["data"] = data,
            });
        }

        option["series"] = series;
    }

    private static void BuildHeatmap(ChatChartSpec spec, ChatChartTheme theme, JsonObject option)
    {
        var values = spec.Series.SelectMany(series => series.Data).ToList();
        var data = new JsonArray();
        for (var row = 0; row < spec.Series.Count; row++)
            for (var column = 0; column < spec.X.Count; column++)
                data.Add(new JsonArray(column, row, spec.Series[row].Data[column]));

        var cellCount = spec.X.Count * spec.Series.Count;
        option["grid"] = new JsonObject { ["left"] = 4, ["right"] = 16, ["top"] = 8, ["bottom"] = 56, ["containLabel"] = true };
        option["xAxis"] = HeatmapAxis(spec.X, theme, spec.XLabel, isRows: false);
        option["yAxis"] = HeatmapAxis(spec.Series.Select(series => series.Name), theme, name: null, isRows: true);
        option["visualMap"] = new JsonObject
        {
            ["min"] = values.Min(),
            ["max"] = values.Max(),
            ["calculable"] = false,
            ["orient"] = "horizontal",
            ["left"] = "center",
            ["bottom"] = 0,
            ["itemHeight"] = 160,
            ["itemWidth"] = 10,
            ["text"] = new JsonArray(ChatChartMarkdown.FormatValue(values.Max()), ChatChartMarkdown.FormatValue(values.Min())),
            ["textStyle"] = new JsonObject { ["color"] = theme.Muted, ["fontSize"] = AXIS_FONT_SIZE },
            ["inRange"] = new JsonObject { ["color"] = Strings(theme.Sequential) },
        };

        option["series"] = new JsonArray(new JsonObject
        {
            ["name"] = spec.Title,
            ["type"] = "heatmap",
            ["data"] = data,
            ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Plot, ["borderWidth"] = MARK_GAP, ["borderRadius"] = 2 },
            ["label"] = new JsonObject
            {
                ["show"] = cellCount <= MAX_HEATMAP_CELL_LABELS,
                ["fontSize"] = AXIS_FONT_SIZE,
                ["color"] = theme.Ink,
                ["textBorderColor"] = theme.Plot,
                ["textBorderWidth"] = 2,
            },
            ["emphasis"] = new JsonObject { ["itemStyle"] = new JsonObject { ["borderColor"] = theme.Ink, ["borderWidth"] = 1 } },
        });
    }

    private static JsonObject HeatmapAxis(IEnumerable<string> entries, ChatChartTheme theme, string? name, bool isRows) => new()
    {
        ["type"] = "category",
        ["data"] = Strings(entries),
        ["inverse"] = isRows,
        ["splitArea"] = new JsonObject { ["show"] = false },
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject { ["show"] = false },
        ["axisLabel"] = AxisLabel(theme),
        ["name"] = name,
        ["nameLocation"] = "middle",
        ["nameGap"] = 28,
        ["nameTextStyle"] = AxisName(theme),
    };

    private static JsonArray Strings(IEnumerable<string> values) => new([..values.Select(value => (JsonNode?)JsonValue.Create(value))]);
}