using System.Text.Json.Serialization;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// The contracts with which System.Text.Json reads and writes the stored analyses of Word templates, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(DocumentTemplateAnalysis))]
internal sealed partial class DocumentTemplateAnalysisJsonContext : JsonSerializerContext;