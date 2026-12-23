using System.Text.Json.Serialization;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// The contracts with which System.Text.Json reads and writes the stored descriptions of images and the answers about them, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(StoredImageDescription))]
[JsonSerializable(typeof(StoredImageAnswer))]
internal sealed partial class ImageDescriptionStoreJsonContext : JsonSerializerContext;