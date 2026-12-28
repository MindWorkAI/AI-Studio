using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Provider;

namespace AIStudio.Settings;

/// <summary>
/// Reads and writes how much the user trusts each provider.
/// </summary>
/// <remarks>
/// Here, a confidence level is no minimum which a provider has to reach, but the level a provider has. So an unknown
/// one counts as UNTRUSTED, not as HIGH. A provider which this version does not know is left out, since several of
/// them would end up as the same one.<br/><br/>
///
/// Belongs to the options of the settings instead of to the property: the value a user had before a configuration
/// plugin took the setting over is stored on its own, where no attribute of the property reaches it.
/// </remarks>
internal sealed class CustomConfidenceSchemeConverter : JsonConverter<Dictionary<LLMProviders, ConfidenceLevel>>
{
    private static readonly ILogger<CustomConfidenceSchemeConverter> LOG = Program.LOGGER_FACTORY.CreateLogger<CustomConfidenceSchemeConverter>();

    /// <inheritdoc />
    public override Dictionary<LLMProviders, ConfidenceLevel> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not JsonTokenType.StartObject)
            throw new JsonException($"Cannot read the confidence levels of the providers from the token type '{reader.TokenType}'.");

        var scheme = new Dictionary<LLMProviders, ConfidenceLevel>();
        while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
        {
            if (TolerantEnumConverter.TryReadName(ref reader, typeof(LLMProviders), out var provider))
            {
                reader.Read();
                scheme[(LLMProviders)provider] = (ConfidenceLevel)TolerantEnumConverter.ReadName(ref reader, typeof(ConfidenceLevel), ConfidenceLevel.UNTRUSTED);
            }
            else
            {
                LOG.LogWarning("Cannot read '{Name}' as '{Enumeration}' enum. Leaving out the confidence level of this provider.", reader.GetString(), nameof(LLMProviders));
                reader.Read();
                reader.TrySkip();
            }
        }

        return scheme;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Dictionary<LLMProviders, ConfidenceLevel> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (provider, confidenceLevel) in value)
            writer.WriteString(provider.ToString(), confidenceLevel.ToString());

        writer.WriteEndObject();
    }
}