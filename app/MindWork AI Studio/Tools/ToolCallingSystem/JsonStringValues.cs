using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Reads the string values of JSON in document order, and puts others in their place in the same order.
/// </summary>
/// <remarks>
/// The order is a contract between Collect and Replace: ToolResultHostFilter collects the texts of a result, has
/// them filtered as one list, and puts each filtered text back where Collect found it. Both walk objects by their
/// properties and arrays by their items, and both leave property names out, since those belong to the structure the
/// tool returned rather than to its text. Change one of them, and the other has to follow.
/// </remarks>
internal static class JsonStringValues
{
    /// <summary>
    /// Collects every text value of a JSON value, also those inside arrays and objects, but no property names.
    /// </summary>
    /// <param name="element">The JSON value.</param>
    /// <param name="texts">Where the texts go.</param>
    public static void Collect(JsonElement element, List<string> texts)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                texts.Add(element.GetString() ?? string.Empty);
                break;

            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                    Collect(property.Value, texts);

                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    Collect(item, texts);

                break;
        }
    }

    /// <summary>
    /// Collects every text value of a JSON node in document order, also those inside arrays and objects, but no property names.
    /// </summary>
    /// <param name="node">The JSON node.</param>
    /// <param name="texts">Where the texts go.</param>
    public static void Collect(JsonNode? node, List<string> texts)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                foreach (var property in jsonObject)
                    Collect(property.Value, texts);

                break;

            case JsonArray jsonArray:
                foreach (var item in jsonArray)
                    Collect(item, texts);

                break;

            case JsonValue jsonValue when jsonValue.GetValueKind() is JsonValueKind.String:
                texts.Add(jsonValue.GetValue<string>());
                break;
        }
    }

    /// <summary>
    /// Copies a JSON node, with every string value replaced by the next one given, in the order Collect found them.
    /// </summary>
    /// <remarks>
    /// A copy, so the node the tool returned stays untouched; the tool may keep it.
    /// </remarks>
    /// <param name="node">The JSON node.</param>
    /// <param name="nextText">Gives the text for the next string value.</param>
    /// <returns>The copy.</returns>
    public static JsonNode? Replace(JsonNode? node, Func<string> nextText) => node switch
    {
        JsonObject jsonObject => new JsonObject(jsonObject.Select(property => KeyValuePair.Create(property.Key, Replace(property.Value, nextText))).ToList()),
        JsonArray jsonArray => new JsonArray(jsonArray.Select(item => Replace(item, nextText)).ToArray()),
        JsonValue jsonValue when jsonValue.GetValueKind() is JsonValueKind.String => JsonValue.Create(nextText()),
        _ => node?.DeepClone(),
    };
}