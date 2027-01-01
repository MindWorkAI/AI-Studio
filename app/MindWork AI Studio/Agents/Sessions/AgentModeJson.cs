using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Chat;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// The JSON options of the files of the agent team.
/// </summary>
/// <remarks>
/// The files stay readable for people who look into the data folder: enumerations by name, and umlauts as they are rather
/// than as escapes. The relaxed encoder is fine here, because nothing embeds these files into HTML.<br/><br/>
///
/// Properties this version does not know are passed over, since a newer version may have written them. What is required,
/// in turn, has to be there, also the parts of a record such as ChatRestrictions: a file which says nothing about its
/// restrictions must not count as public.
/// </remarks>
internal static class AgentModeJson
{
    /// <summary>
    /// For the files which hold one value.
    /// </summary>
    internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters =
        {
            new AgentEnumConverterFactory(),

            // What a session shares with a chat. The last one is left for an enumeration without an entry in either factory:
            new ChatEnumConverterFactory(),
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper),
        },
        TypeInfoResolver = AgentModeJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// For the files which hold one value per line.
    /// </summary>
    /// <remarks>
    /// Whatever a text holds, no line break of it gets into the file: JSON escapes them all.
    /// </remarks>
    internal static readonly JsonSerializerOptions LINE_OPTIONS = new JsonSerializerOptions(OPTIONS)
    {
        WriteIndented = false,
        TypeInfoResolver = AgentModeJsonContext.Default,
    }.AsReadOnly();
}