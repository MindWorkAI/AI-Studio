using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Says what a call of a tool plugin is about to do, with the sentences of its Confirmation.
/// </summary>
/// <remarks>
/// The host puts the arguments into the sentences, and no code of the plugin runs: before the user
/// confirms a call, Lua must not get to see it. The sentences are the words of the plugin, so AI
/// Studio does not translate them.<br/><br/>
/// The user has to see everything a call passes on. An argument none of the shown sentences names is
/// therefore listed below them, whether the plugin forgot it or its sentence was left out. A list
/// appears there as its entries, separated by commas, as a sentence shows it.
/// </remarks>
internal static class ToolPluginCallDescriber
{
    /// <summary>
    /// Up to this size, a double holds every whole number exactly.
    /// </summary>
    private const double MAX_SAFE_INTEGER = 9_007_199_254_740_992d;

    // The user reads the JSON, and no web page embeds it, so only what JSON itself requires is escaped:
    private static readonly JsonWriterOptions COMPACT_JSON_OPTIONS = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Describes a call.
    /// </summary>
    /// <remarks>
    /// A sentence is left out when an argument it names is missing. The first sentence always stands,
    /// since it may name required arguments only.
    /// </remarks>
    /// <param name="confirmation">The sentences of the tool, after the prompt injection filter went over them.</param>
    /// <param name="arguments">The arguments the model passed, which fit the schema of the tool.</param>
    /// <returns>The description.</returns>
    public static ToolCallDescription Describe(IReadOnlyList<ToolPluginConfirmationSentence> confirmation, JsonElement arguments)
    {
        // A null counts the same as leaving the argument out, as it does for the call itself:
        var values = arguments.ValueKind is JsonValueKind.Object
            ? arguments.EnumerateObject().Where(argument => argument.Value.ValueKind is not JsonValueKind.Null).ToDictionary(argument => argument.Name, argument => argument.Value, StringComparer.Ordinal)
            : [];

        var shownSentences = confirmation.Where(sentence => sentence.ParameterNames.All(values.ContainsKey)).ToList();
        var namedArguments = shownSentences.SelectMany(sentence => sentence.ParameterNames).ToHashSet(StringComparer.Ordinal);
        return new ToolCallDescription(shownSentences.Select(sentence => new ToolCallSentence(sentence.Template, sentence.ParameterNames.Select(name => ToValue(values[name])).ToList())).ToList())
        {
            Details = values.Where(value => !namedArguments.Contains(value.Key)).ToDictionary(value => value.Key, value => ToDetail(value.Value), StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// The value a sentence shows for an argument: each entry of a list on its own, everything else as one text.
    /// </summary>
    private static ToolCallValue ToValue(JsonElement argument) => argument.ValueKind is JsonValueKind.Array && argument.GetArrayLength() > 0
        ? ToolCallValue.List(argument.EnumerateArray().Select(ToText).ToList())
        : ToolCallValue.Of(ToText(argument));

    /// <summary>
    /// The text the details show for an argument: the entries of a list separated by commas, everything else as one text.
    /// </summary>
    private static string ToDetail(JsonElement argument) => argument.ValueKind is JsonValueKind.Array && argument.GetArrayLength() > 0
        ? string.Join(", ", argument.EnumerateArray().Select(ToText))
        : ToText(argument);

    private static string ToText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.Number => ToText(value.GetDouble()),
        _ => ToCompactJson(value),
    };

    /// <summary>
    /// Writes a number the way the language in use writes it.
    /// </summary>
    /// <remarks>
    /// Lua gets every number as a double, so the user sees that value. The thousands are not separated:
    /// the number may be a year or the number of an employee.
    /// </remarks>
    private static string ToText(double number) => Math.Floor(number) == number && Math.Abs(number) <= MAX_SAFE_INTEGER
        ? ((long)number).ToString(I18N.I.Culture)
        : number.ToString(I18N.I.Culture);

    private static string ToCompactJson(JsonElement value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, COMPACT_JSON_OPTIONS))
            value.WriteTo(writer);

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}