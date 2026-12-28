using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Chat.Charts;

/// <summary>
/// What a model asked to show as a chart: the kind of chart, its texts, and its data, but no colors.
/// </summary>
/// <remarks>
/// The renderer assigns the colors from the fixed slots of the chart design system, in the order of
/// the series. Every spec which reaches a message passed <see cref="ChatChartValidator"/>.
/// <br/><br/>
/// A newer version of AI Studio may have stored a spec which this one does not understand, see IsKnown. The chat
/// is still read then, and it keeps everything of the spec when it is stored again, so that the newer version
/// shows the chart as before.
/// </remarks>
public sealed class ChatChartSpec
{
    /// <summary>
    /// The kind of chart, by the name the chat keeps, e.g., BAR.
    /// </summary>
    [JsonPropertyName("type")]
    public string TypeName { get; set; } = nameof(ChatChartType.BAR);

    /// <summary>
    /// The kind of chart, or null when only a newer version of AI Studio knows it.
    /// </summary>
    [JsonIgnore]
    public ChatChartType? Type
    {
        get => EnumNames<ChatChartType>.Find(this.TypeName);
        set => this.TypeName = value?.ToString() ?? string.Empty;
    }

    /// <summary>
    /// The title, which states what the chart shows.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// An optional second line below the title, e.g., the period or the source of the data.
    /// </summary>
    public string? Subtitle { get; set; }

    /// <summary>
    /// The optional unit of all values, e.g., "%" or "million EUR".
    /// </summary>
    public string? Unit { get; set; }

    /// <summary>
    /// What the entries of the x axis are, by the name the chat keeps, e.g., CATEGORY.
    /// </summary>
    [JsonPropertyName("x_axis")]
    public string XAxisName { get; set; } = nameof(ChatChartAxis.CATEGORY);

    /// <summary>
    /// What the entries of the x axis are, or null when only a newer version of AI Studio knows it.
    /// </summary>
    [JsonIgnore]
    public ChatChartAxis? XAxis
    {
        get => EnumNames<ChatChartAxis>.Find(this.XAxisName);
        set => this.XAxisName = value?.ToString() ?? string.Empty;
    }

    /// <summary>
    /// The optional name of the x axis, which is also the header of the first column of the table.
    /// </summary>
    public string? XLabel { get; set; }

    /// <summary>
    /// The entries of the x axis: the categories, timestamps, or numbers, depending on <see cref="XAxis"/>.
    /// </summary>
    public List<string> X { get; set; } = [];

    /// <summary>
    /// The series, each with one value per entry of <see cref="X"/>.
    /// </summary>
    public List<ChatChartSeries> Series { get; set; } = [];

    /// <summary>
    /// An optional entry of <see cref="X"/> to put in focus, shown with a band behind it.
    /// </summary>
    public string? Highlight { get; set; }

    /// <summary>
    /// What a newer version of AI Studio stored in addition, kept as it is; null when there is nothing.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    /// <summary>
    /// Whether this version of AI Studio knows the kind of the chart and of its x axis, so that it can show the chart.
    /// </summary>
    [JsonIgnore]
    public bool IsKnown => this.Type is not null && this.XAxis is not null;

    /// <summary>
    /// Copies the spec, so that a clone of a message never shares it.
    /// </summary>
    public ChatChartSpec DeepClone() => new()
    {
        TypeName = this.TypeName,
        Title = this.Title,
        Subtitle = this.Subtitle,
        Unit = this.Unit,
        XAxisName = this.XAxisName,
        XLabel = this.XLabel,
        X = [..this.X],
        Series = [..this.Series.Select(series => series.DeepClone())],
        Highlight = this.Highlight,
        UnknownProperties = this.UnknownProperties is null ? null : new(this.UnknownProperties),
    };
}