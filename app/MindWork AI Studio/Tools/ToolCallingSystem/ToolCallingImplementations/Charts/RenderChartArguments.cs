using System.Text.Json;

using AIStudio.Chat.Charts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;

/// <summary>
/// Reads the arguments of <c>render_chart</c> into a chart spec, which still has to pass ChatChartValidator.
/// </summary>
/// <remarks>
/// This reads only the shape: which arguments are there, and whether they are strings, lists, and numbers.
/// Whether the chart makes sense, e.g., one value per entry of the x axis, is for the validator, which names
/// every issue at once.
/// </remarks>
internal static class RenderChartArguments
{
    public const string TYPE = "type";
    public const string TITLE = "title";
    public const string SUBTITLE = "subtitle";
    public const string UNIT = "unit";
    public const string X_AXIS = "x_axis";
    public const string X_LABEL = "x_label";
    public const string X = "x";
    public const string SERIES = "series";
    public const string SERIES_NAME = "name";
    public const string SERIES_DATA = "data";
    public const string HIGHLIGHT = "highlight";

    /// <summary>
    /// The chart types, as the model names them.
    /// </summary>
    public static readonly IReadOnlyList<string> TYPES = [..Enum.GetValues<ChatChartType>().Select(type => type.ToString().ToLowerInvariant())];

    /// <summary>
    /// The kinds of x axes, as the model names them.
    /// </summary>
    public static readonly IReadOnlyList<string> AXES = [..Enum.GetValues<ChatChartAxis>().Select(axis => axis.ToString().ToLowerInvariant())];

    /// <summary>
    /// Reads the arguments into a chart spec.
    /// </summary>
    /// <exception cref="ArgumentException">An argument is missing or has the wrong shape.</exception>
    public static ChatChartSpec Read(JsonElement arguments) => new()
    {
        Type = Enum.Parse<ChatChartType>(ToolArgumentReader.ReadRequiredChoice(arguments, TYPE, TYPES), ignoreCase: true),
        Title = ToolArgumentReader.ReadRequiredString(arguments, TITLE),
        Subtitle = ToolArgumentReader.ReadOptionalString(arguments, SUBTITLE, "for a chart without a subtitle"),
        Unit = ToolArgumentReader.ReadOptionalString(arguments, UNIT, "when the values have no unit"),
        XAxis = ReadAxis(arguments),
        XLabel = ToolArgumentReader.ReadOptionalString(arguments, X_LABEL, "for an x axis without a name"),
        X = ReadX(arguments),
        Series = ReadSeries(arguments),
        Highlight = ToolArgumentReader.ReadOptionalString(arguments, HIGHLIGHT, "to put no entry in focus"),
    };

    private static ChatChartAxis ReadAxis(JsonElement arguments)
    {
        var axis = ToolArgumentReader.ReadOptionalChoice(arguments, X_AXIS, AXES, "for categories");
        return axis is null ? ChatChartAxis.CATEGORY : Enum.Parse<ChatChartAxis>(axis, ignoreCase: true);
    }

    private static List<string> ReadX(JsonElement arguments)
    {
        var value = GetRequiredArray(arguments, X, "a list of strings: the categories, timestamps, or numbers of the x axis");
        var entries = new List<string>(value.GetArrayLength());
        var index = 0;
        foreach (var entry in value.EnumerateArray())
        {
            entries.Add(entry.ValueKind switch
            {
                JsonValueKind.String => entry.GetString() ?? string.Empty,

                // A number on a numeric axis means the same as its text, so it needs no refusal:
                JsonValueKind.Number => entry.GetRawText(),

                _ => throw new ArgumentException($"`{X}[{index}]` must be a string, but was {entry.ValueKind.ToString().ToLowerInvariant()}."),
            });

            index++;
        }

        return entries;
    }

    private static List<ChatChartSeries> ReadSeries(JsonElement arguments)
    {
        var value = GetRequiredArray(arguments, SERIES, $"a list of objects, each with `{SERIES_NAME}` and `{SERIES_DATA}`");
        var series = new List<ChatChartSeries>(value.GetArrayLength());
        var index = 0;
        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind is not JsonValueKind.Object)
                throw new ArgumentException($"`{SERIES}[{index}]` must be an object with `{SERIES_NAME}` and `{SERIES_DATA}`.");

            if (!entry.TryGetProperty(SERIES_NAME, out var name) || name.ValueKind is not JsonValueKind.String)
                throw new ArgumentException($"`{SERIES}[{index}].{SERIES_NAME}` must be a string.");

            if (!entry.TryGetProperty(SERIES_DATA, out var data) || data.ValueKind is not JsonValueKind.Array)
                throw new ArgumentException($"`{SERIES}[{index}].{SERIES_DATA}` must be a list of numbers.");

            var values = new List<double>(data.GetArrayLength());
            var valueIndex = 0;
            foreach (var number in data.EnumerateArray())
            {
                if (number.ValueKind is not JsonValueKind.Number || !number.TryGetDouble(out var parsed))
                    throw new ArgumentException($"`{SERIES}[{index}].{SERIES_DATA}[{valueIndex}]` must be a number, but was {number.ValueKind.ToString().ToLowerInvariant()}. Every entry of `{X}` needs a value; leave out entries without one.");

                values.Add(parsed);
                valueIndex++;
            }

            series.Add(new() { Name = name.GetString() ?? string.Empty, Data = values });
            index++;
        }

        return series;
    }

    private static JsonElement GetRequiredArray(JsonElement arguments, string propertyName, string expectation)
    {
        if (!arguments.TryGetProperty(propertyName, out var value) || value.ValueKind is JsonValueKind.Null)
            throw new ArgumentException($"Missing required argument '{propertyName}'. It must be {expectation}.");

        if (value.ValueKind is not JsonValueKind.Array)
            throw new ArgumentException($"Argument '{propertyName}' must be {expectation}.");

        return value;
    }
}