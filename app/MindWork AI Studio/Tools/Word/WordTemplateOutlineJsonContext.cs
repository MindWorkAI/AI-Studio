using System.Text.Json.Serialization;

namespace AIStudio.Tools.Word;

/// <summary>
/// The contracts with which System.Text.Json writes the outline of a Word template for a model, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(WordTemplateOutline))]
internal sealed partial class WordTemplateOutlineJsonContext : JsonSerializerContext;