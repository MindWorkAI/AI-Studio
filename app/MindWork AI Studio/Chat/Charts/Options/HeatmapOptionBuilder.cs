using System.Globalization;
using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts.Options;

/// <summary>
/// Builds a heatmap, with one ECharts series per row, so that the tooltip of a cell names its row.
/// </summary>
public sealed class HeatmapOptionBuilder(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture) : ChartOptionBuilder(spec, theme, culture)
{
    private const int ROW_HEIGHT = 32;
    private const int SCALE_WIDTH = 160;
    private const int SCALE_HEIGHT = 10;
    private const int SCALE_SPACE = 44;
    private const int FRAME_WIDTH = 3;

    /// <summary>
    /// The width in pixels which the columns have together, even in a narrow window.
    /// </summary>
    private const int COLUMNS_WIDTH = 480;

    /// <summary>
    /// The width in pixels of a digit in a cell, and of the space around a value.
    /// </summary>
    private const int DIGIT_WIDTH = 7;

    /// <summary>
    /// From this step of the sequential scale on, a cell is dark enough for light text.
    /// </summary>
    private const int FIRST_DARK_STEP = 5;

    private readonly double min = spec.Series.Min(row => row.Data.Min());
    private readonly double max = spec.Series.Max(row => row.Data.Max());

    /// <summary>
    /// The height of the plot in pixels, which grows with the number of rows.
    /// </summary>
    public static int PlotHeight(ChatChartSpec spec) => 80 + SCALE_SPACE + ROW_HEIGHT * spec.Series.Count;

    #region Overrides of ChartOptionBuilder

    protected override void AddChart(JsonObject option)
    {
        var grid = Grid(nameAbove: null, this.Spec.XLabel, hasLegend: false);
        grid["bottom"] = grid["bottom"]!.GetValue<int>() + SCALE_SPACE;

        option["grid"] = grid;
        option["xAxis"] = this.Columns();
        option["yAxis"] = this.Rows();
        option["visualMap"] = this.Scale();

        var showsValues = this.ValuesFitTheirCells();
        option["series"] = new JsonArray([..this.Spec.Series.Select((_, index) => this.Row(index, showsValues))]);
    }

    #endregion

    private JsonObject Columns()
    {
        var categories = this.Spec.XAxis is ChatChartAxis.TIME ? ChatChartTimeFormat.AsCategories(this.Spec.X, this.Culture) : this.Spec.X;
        var columns = this.CategoryAxis(categories, isVertical: false);
        if (this.HighlightIndex >= 0)
            columns["data"]![this.HighlightIndex] = new JsonObject
            {
                ["value"] = categories[this.HighlightIndex],
                ["textStyle"] = new JsonObject { ["color"] = this.Theme.Ink, ["fontWeight"] = 500 },
            };

        return columns;
    }

    private JsonObject Rows() => new()
    {
        ["type"] = "category",
        ["data"] = Strings(this.Spec.Series.Select(row => row.Name)),

        // The first row stands on top, as in the table:
        ["inverse"] = true,
        ["axisTick"] = new JsonObject { ["show"] = false },
        ["axisLine"] = new JsonObject { ["show"] = false },
        ["axisLabel"] = this.RowLabel(),
    };

    private JsonObject Scale() => new()
    {
        // Without a difference between the values, there is no scale to show:
        ["show"] = this.max > this.min,
        ["type"] = "continuous",
        ["min"] = this.min,
        ["max"] = this.max,
        ["inRange"] = new JsonObject { ["color"] = Strings(this.Theme.Sequential) },
        ["orient"] = "horizontal",
        ["left"] = "center",
        ["bottom"] = 0,
        ["itemWidth"] = SCALE_HEIGHT,
        ["itemHeight"] = SCALE_WIDTH,

        // ECharts expects the text at the end of the scale first:
        ["text"] = new JsonArray(this.Display(this.max), this.Display(this.min)),
        ["textStyle"] = new JsonObject { ["color"] = this.Theme.Muted, ["fontSize"] = AXIS_FONT_SIZE },
    };

    private JsonObject Row(int rowIndex, bool showsValues) => new()
    {
        ["name"] = this.Spec.Series[rowIndex].Name,
        ["type"] = "heatmap",
        ["itemStyle"] = new JsonObject { ["borderColor"] = this.Theme.Plot, ["borderWidth"] = MARK_GAP / 2, ["borderRadius"] = MARK_GAP },
        ["label"] = new JsonObject { ["show"] = showsValues, ["fontSize"] = VALUE_LABEL_FONT_SIZE, ["fontWeight"] = 500 },
        ["labelLayout"] = new JsonObject { ["hideOverlap"] = true },
        ["data"] = new JsonArray([..this.Spec.Series[rowIndex].Data.Select((value, columnIndex) => this.Cell(columnIndex, rowIndex, value))]),
    };

    private JsonObject Cell(int columnIndex, int rowIndex, double value)
    {
        var cell = new JsonObject
        {
            ["value"] = new JsonArray(columnIndex, rowIndex, value),
            ["label"] = new JsonObject { ["color"] = this.TextColor(value), ["formatter"] = this.Display(value) },
        };

        // A band of sun, as other charts have it, would hide behind the cells:
        if (columnIndex == this.HighlightIndex)
            cell["itemStyle"] = new JsonObject { ["borderColor"] = this.Theme.Sun, ["borderWidth"] = FRAME_WIDTH };

        return cell;
    }

    /// <summary>
    /// Whether every value is narrower than its cell. ECharts draws a wider one nevertheless; in a heatmap with many
    /// columns, only the colors and the tooltip therefore tell the values.
    /// </summary>
    private bool ValuesFitTheirCells()
    {
        var longest = this.Spec.Series.Max(row => row.Data.Max(value => this.Display(value).Length));
        return (longest + 1) * DIGIT_WIDTH * this.Spec.X.Count <= COLUMNS_WIDTH;
    }

    /// <summary>
    /// The color of the text in a cell, which stays readable on the color which the scale gives the cell.
    /// </summary>
    private string TextColor(double value)
    {
        // The scale shows its middle when all values are the same:
        var position = this.max > this.min ? (value - this.min) / (this.max - this.min) : 0.5;
        return position * (this.Theme.Sequential.Count - 1) >= FIRST_DARK_STEP ? ChatChartTheme.TEXT_ON_DARK_CELL : ChatChartTheme.TEXT_ON_LIGHT_CELL;
    }
}