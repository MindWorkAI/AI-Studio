using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using AIStudio.Components;

namespace AIStudio.Chat;

/// <summary>
/// Reads and writes the data sources which an AI operation selected for a chat, and leaves out those this version of
/// AI Studio cannot read.
/// </summary>
/// <remarks>
/// A newer version may know more types of data sources. The list only shows what was selected last, and the next
/// selection replaces it, so a missing entry costs nothing, while an unreadable one would cost the whole chat.<br/><br/>
///
/// The converter hides DataSourceAISelected from the generator of the contracts, so ChatJsonContext names this type
/// on its own.
/// </remarks>
internal sealed class AISelectedDataSourcesConverter : JsonConverter<IReadOnlyList<DataSourceAISelected>>
{
    private static readonly ILogger<AISelectedDataSourcesConverter> LOG = Program.LOGGER_FACTORY.CreateLogger<AISelectedDataSourcesConverter>();

    private static int HAS_REPORTED_UNREADABLE_DATA_SOURCE;

    /// <inheritdoc />
    public override IReadOnlyList<DataSourceAISelected> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var storedDataSources = JsonElement.ParseValue(ref reader);
        if (storedDataSources.ValueKind is not JsonValueKind.Array)
            return [];

        var typeInfo = GetTypeInfo(options);
        var dataSources = new List<DataSourceAISelected>(storedDataSources.GetArrayLength());
        foreach (var storedDataSource in storedDataSources.EnumerateArray())
        {
            try
            {
                if (storedDataSource.Deserialize(typeInfo) is { } dataSource)
                    dataSources.Add(dataSource);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                ReportUnreadableDataSource();
            }
        }

        return dataSources;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, IReadOnlyList<DataSourceAISelected> value, JsonSerializerOptions options)
    {
        var typeInfo = GetTypeInfo(options);
        writer.WriteStartArray();
        foreach (var dataSource in value)
            JsonSerializer.Serialize(writer, dataSource, typeInfo);

        writer.WriteEndArray();
    }

    private static JsonTypeInfo<DataSourceAISelected> GetTypeInfo(JsonSerializerOptions options) => (JsonTypeInfo<DataSourceAISelected>)options.GetTypeInfo(typeof(DataSourceAISelected));

    /// <summary>
    /// Logs the first one only, since a search reads every chat, and without the exception, whose text may quote a
    /// chat which somebody imported.
    /// </summary>
    private static void ReportUnreadableDataSource()
    {
        if (Interlocked.Exchange(ref HAS_REPORTED_UNREADABLE_DATA_SOURCE, 1) is 0)
            LOG.LogWarning("A chat names a data source selected by an AI operation which this version of AI Studio cannot read, e.g., because a newer version stored the chat. Such data sources are left out of the chat. This is reported once.");
    }
}