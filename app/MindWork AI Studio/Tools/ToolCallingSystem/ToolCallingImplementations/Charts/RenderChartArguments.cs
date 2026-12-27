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
        const string EXPECTATION = "a list of strings: the categories, timestamps, or numbers of the x axis";
        if (!arguments.TryGetProperty(X, out var value) || value.ValueKind is JsonValueKind.Null)
            throw new ArgumentException($"Missing required argument '{X}'. It must be {EXPECTATION}.");

        if (value.ValueKind is not JsonValueKind.Array)
            throw new ArgumentException($"Argument '{X}' must be {EXPECTATION}, but was {ToolArgumentReader.Echo(value)}.");

        var entries = new List<string>(value.GetArrayLength());
        foreach (var entry in value.EnumerateArray())
        {
            // A number on a numeric axis means the same as its text, so it needs no refusal:
            if (entry.ValueKind is JsonValueKind.Number)
                entries.Add(entry.GetRawText());
            else if (ToolArgumentReader.TryGetText(entry, out var text))
                entries.Add(text);
            else
                throw new ArgumentException($"`{X}[{entries.Count}]` must be a string, but was {ToolArgumentReader.Echo(entry)}.");
        }

        return entries;
    }

    private static List<ChatChartSeries> ReadSeries(JsonElement arguments)
    {
        var items = ToolArgumentReader.ReadRequiredObjects(arguments, SERIES, $"an object with the string '{SERIES_NAME}' and the list of numbers '{SERIES_DATA}'");
        var series = new List<ChatChartSeries>(items.Count);
        foreach (var item in items)
        {
            if (!item.TryGetProperty(SERIES_NAME, out var nameValue) || !ToolArgumentReader.TryGetText(nameValue, out var name))
                throw new ArgumentException($"`{SERIES}[{series.Count}].{SERIES_NAME}` must be a string.");

            if (!item.TryGetProperty(SERIES_DATA, out var data) || data.ValueKind is not JsonValueKind.Array)
                throw new ArgumentException($"`{SERIES}[{series.Count}].{SERIES_DATA}` must be a list of numbers.");

            var values = new List<double>(data.GetArrayLength());
            foreach (var number in data.EnumerateArray())
                values.Add(number.ValueKind is JsonValueKind.Number && number.TryGetDouble(out var parsed)
                    ? parsed
                    : throw new ArgumentException($"`{SERIES}[{series.Count}].{SERIES_DATA}[{values.Count}]` must be a number, but was {ToolArgumentReader.Echo(number)}. Every entry of `{X}` needs a value; leave out entries without one."));

            series.Add(new() { Name = name, Data = values });
        }

        return series;
    }
}