using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Chat;

/// <summary>
/// Reads and writes one enumeration of a chat, or of a session of the agent team, and takes a value this version of AI
/// Studio does not know for another one.
/// </summary>
/// <remarks>
/// Writing, and reading a known value, stay with the converter of System.Text.Json, so the files of chats look as ever.
/// </remarks>
/// <typeparam name="TEnum">The enumeration.</typeparam>
internal sealed class ChatEnumConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
{
    private static readonly ILogger<ChatEnumConverter<TEnum>> LOG = Program.LOGGER_FACTORY.CreateLogger<ChatEnumConverter<TEnum>>();

    private readonly JsonConverter<TEnum> converter;
    private int hasReportedUnknownValue;

    /// <summary>
    /// Creates the converter.
    /// </summary>
    /// <param name="whenUnknown">What an unknown value counts as.</param>
    /// <param name="options">The options the converter belongs to.</param>
    public ChatEnumConverter(TEnum whenUnknown, JsonSerializerOptions options)
    {
        this.WhenUnknown = whenUnknown;
        this.converter = (JsonConverter<TEnum>)new JsonStringEnumConverter<TEnum>(JsonNamingPolicy.SnakeCaseUpper).CreateConverter(typeof(TEnum), options);
    }

    /// <summary>
    /// What an unknown value counts as, see ChatEnumConverterFactory.
    /// </summary>
    public TEnum WhenUnknown { get; }

    /// <inheritdoc />
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        try
        {
            // A number is read as it is, whether it names a value or not:
            var value = this.converter.Read(ref reader, typeToConvert, options);
            if (Enum.IsDefined(value))
                return value;
        }
        catch (JsonException)
        {
            // A newer version may even have stored something else than a name here, which has to be passed over as a whole:
            reader.TrySkip();
        }

        this.ReportUnknownValue();
        return this.WhenUnknown;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => this.converter.Write(writer, value, options);

    /// <summary>
    /// Logs the first unknown value only, since a search reads every chat, and a chat may hold thousands of them. The
    /// value itself stays out of the log, because it may come from a chat which somebody imported.
    /// </summary>
    private void ReportUnknownValue()
    {
        if (Interlocked.Exchange(ref this.hasReportedUnknownValue, 1) is 0)
            LOG.LogWarning("A stored file holds a value of '{Enumeration}' which this version of AI Studio does not know, e.g., because a newer version stored the file. Such values count as '{WhenUnknown}'. This is reported once.", typeof(TEnum).Name, this.WhenUnknown);
    }
}