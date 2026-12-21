using System.Text.Json.Serialization;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// The contracts with which System.Text.Json writes a Word template for the model which fills it, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(DocumentTemplateFillingPrompt))]
internal sealed partial class DocumentTemplateFillingPromptJsonContext : JsonSerializerContext;