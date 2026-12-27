using System.Text.Json.Serialization;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The contracts with which System.Text.Json reads and writes the files of calculation results, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(CalculationResultHeader))]
[JsonSerializable(typeof(CalculationResultRow))]
internal sealed partial class CalculationResultJsonContext : JsonSerializerContext;