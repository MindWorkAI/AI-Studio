using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The arguments a tool of a plugin takes, as a JSON schema the host wrote from the Lua table of the plugin.
/// </summary>
/// <param name="Schema">The JSON schema, with additionalProperties set to false on every object.</param>
/// <param name="IsStrict">Whether the tool may be offered in strict mode.</param>
/// <param name="PropertyNames">The names of the arguments at the top level, sorted.</param>
/// <param name="RequiredNames">The names of the arguments at the top level which the model has to pass, as the plugin lists them.</param>
public sealed record ToolPluginParameterSchema(JsonElement Schema, bool IsStrict, IReadOnlyList<string> PropertyNames, IReadOnlyList<string> RequiredNames)
{
    /// <summary>
    /// How somebody reads a schema: indented, and with every character as it is. Blazor encodes the text for the page.
    /// </summary>
    private static readonly JsonWriterOptions READABLE = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
        NewLine = "\n",
    };

    /// <summary>
    /// Writes the schema for somebody who wants to see what the model reads.
    /// </summary>
    public string ToReadableJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, READABLE))
            this.Schema.WriteTo(writer);

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }
}