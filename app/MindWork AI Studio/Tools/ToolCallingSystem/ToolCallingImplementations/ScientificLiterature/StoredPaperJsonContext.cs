using System.Text.Json.Serialization;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// The contracts with which System.Text.Json reads and writes what the cache notes about a paper, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(StoredPaper))]
internal sealed partial class StoredPaperJsonContext : JsonSerializerContext;