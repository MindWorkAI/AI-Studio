using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Chat.Charts;

/// <summary>
/// A named series of a chart, with one value per entry of the x axis.
/// </summary>
public sealed class ChatChartSeries
{
    /// <summary>
    /// The name of the series, shown in the legend and as the header of its column in the table.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The values, one per entry of <see cref="ChatChartSpec.X"/>, in the same order.
    /// </summary>
    public List<double> Data { get; set; } = [];

    /// <summary>
    /// What a newer version of AI Studio stored in addition, kept as it is; null when there is nothing.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    /// <summary>
    /// Copies the series, so that a clone of a message never shares it.
    /// </summary>
    public ChatChartSeries DeepClone() => new()
    {
        Name = this.Name,
        Data = [..this.Data],
        UnknownProperties = this.UnknownProperties is null ? null : new(this.UnknownProperties),
    };
}