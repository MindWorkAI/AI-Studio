using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.AIOperations;

/// <summary>
/// Reads a text of a model answer also when the model wrote it as a JSON value of another kind, e.g., <c>true</c>
/// for a check box or <c>42</c> for an amount.
/// </summary>
/// <remarks>
/// Models write such values without quotes, also when the prompt asks for text, and the whole answer would otherwise
/// count as no JSON of the expected format. A number keeps the digits the model wrote, so that its check sees what the
/// model meant. An object or a list stays no text.
/// </remarks>
public sealed class ModelAnswerTextConverter : JsonConverter<string?>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.Null => null,
        JsonTokenType.String => reader.GetString(),
        JsonTokenType.True => "true",
        JsonTokenType.False => "false",
        JsonTokenType.Number => reader.HasValueSequence ? Encoding.UTF8.GetString(reader.ValueSequence) : Encoding.UTF8.GetString(reader.ValueSpan),

        _ => throw new JsonException($"A text was expected, but the JSON holds {reader.TokenType}."),
    };

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null)
            writer.WriteNullValue();
        else
            writer.WriteStringValue(value);
    }
}