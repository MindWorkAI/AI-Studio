using System.Text.Json.Serialization;

namespace AIStudio.Models.Live;

/// <summary>
/// The contracts with which System.Text.Json reads and writes the stored context windows, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(StoredModelListings))]
internal sealed partial class ModelListingsJsonContext : JsonSerializerContext;