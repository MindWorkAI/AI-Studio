using System.Globalization;
using System.Text.Json.Nodes;

namespace AIStudio.Chat.Charts.Options;

/// <summary>
/// Builds a donut chart, whose parts carry their names and shares.
/// </summary>
public sealed class DonutOptionBuilder(ChatChartSpec spec, ChatChartTheme theme, CultureInfo culture) : ChartOptionBuilder(spec, theme, culture)
{
    #region Overrides of ChartOptionBuilder

    protected override void AddChart(JsonObject option)
    {
        var series = this.Spec.Series[0];
        var total = series.Data.Sum();
        option["series"] = new JsonArray(new JsonObject
        {
            ["name"] = series.Name,
            ["type"] = "pie",
            ["radius"] = new JsonArray("52%", "78%"),
            ["center"] = new JsonArray("50%", "52%"),
            ["selectedMode"] = this.Spec.Highlight is null ? false : "single",
            ["selectedOffset"] = 6,
            ["avoidLabelOverlap"] = true,
            ["itemStyle"] = new JsonObject { ["borderColor"] = this.Theme.Plot, ["borderWidth"] = MARK_GAP, ["borderRadius"] = MARK_RADIUS },
            ["label"] = new JsonObject
            {
                ["show"] = true,
                ["color"] = this.Theme.Text,
                ["fontSize"] = VALUE_LABEL_FONT_SIZE,
            },
            ["labelLine"] = new JsonObject { ["lineStyle"] = new JsonObject { ["color"] = this.Theme.Baseline } },
            ["data"] = new JsonArray([..series.Data.Select((value, index) => this.Part(index, value, value / total))]),
        });
    }

    #endregion

    private JsonObject Part(int index, double value, double share) => new()
    {
        ["name"] = this.Spec.X[index],
        ["value"] = value,
        ["selected"] = index == this.HighlightIndex,
        ["label"] = new JsonObject { ["formatter"] = $"{{b}}\n{ChatChartNumberFormat.DisplayPercentage(share, this.Culture)}" },
    };
}