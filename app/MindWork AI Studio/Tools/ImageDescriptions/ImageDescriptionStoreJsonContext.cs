using System.Text.Json.Serialization;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// The contracts with which System.Text.Json reads and writes the stored descriptions of images, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(StoredImageDescription))]
internal sealed partial class ImageDescriptionStoreJsonContext : JsonSerializerContext;