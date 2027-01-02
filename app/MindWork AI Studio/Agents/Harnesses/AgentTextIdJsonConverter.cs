using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Stores an ID of an agent team as a plain text, also as the key of a table.
/// </summary>
/// <typeparam name="TId">The type of the ID.</typeparam>
public sealed class AgentTextIdJsonConverter<TId> : JsonConverter<TId> where TId : struct, IAgentTextId<TId>
{
    #region Overrides of JsonConverter<TId>

    /// <inheritdoc />
    public override TId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => TId.Of(reader.GetString() ?? throw new JsonException("An ID must be a text, but was null."));

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, TId value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value);

    /// <inheritdoc />
    public override TId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => TId.Of(reader.GetString() ?? string.Empty);

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, TId value, JsonSerializerOptions options) => writer.WritePropertyName(value.Value);

    #endregion
}