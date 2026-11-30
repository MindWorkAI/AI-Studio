using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the outline of a Word template for a model.
/// </summary>
internal static class WordTemplateOutlineJson
{
    /// <summary>
    /// The options with which the outline goes into a prompt: compact, without empty properties, and with the kinds as words.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder writes umlauts and quotation marks of the template as they are, rather than as escapes
    /// which a model might copy into its answer. Nothing embeds this JSON into HTML.
    /// </remarks>
    internal static readonly JsonSerializerOptions PROMPT_OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = WordTemplateOutlineJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// Writes an outline for a prompt.
    /// </summary>
    /// <param name="outline">The outline.</param>
    public static string Write(WordTemplateOutline outline) => JsonSerializer.Serialize(outline, PROMPT_OPTIONS);
}