using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Chat;

/// <summary>
/// Structured data which a renderer may use instead of the canonical text of a message.
/// </summary>
/// <remarks>
/// The text stays canonical: providers, copying, exporting, and every renderer which does not know
/// the presentation use it. ContentPresentationView shows the presentation instead, and falls back to
/// the text when its data cannot be read, e.g., from a chat file which was changed by hand.
/// </remarks>
public sealed class ContentPresentation
{
    private JsonElement? data;
    private int? dataHashCode;

    /// <summary>
    /// The renderer which understands the data, by the name the chat keeps, e.g., SWOT_ANALYSIS.
    /// </summary>
    /// <remarks>
    /// A newer version of AI Studio may have written a name which this one does not know. The message then shows
    /// its text, and it keeps the name when it is stored again, so that the newer version finds its renderer
    /// afterward. Code asks for KnownKind instead. This property has the short name, because chats and the chat
    /// templates in the settings store it as such, each in its own spelling.
    /// </remarks>
    public string Kind { get; set; } = nameof(ContentPresentationKind.NONE);

    /// <summary>
    /// The renderer which understands the data; NONE when this version of AI Studio has no such renderer.
    /// </summary>
    [JsonIgnore]
    public ContentPresentationKind KnownKind
    {
        get => EnumNames<ContentPresentationKind>.Find(this.Kind) ?? ContentPresentationKind.NONE;
        set => this.Kind = value.ToString();
    }

    /// <summary>
    /// The renderer-specific data.
    /// </summary>
    public JsonElement? Data
    {
        get => this.data;
        set
        {
            this.data = value;
            this.dataHashCode = null;
        }
    }

    internal static ContentPresentation Create<T>(ContentPresentationKind kind, T data, JsonSerializerOptions options) => new()
    {
        KnownKind = kind,
        Data = JsonSerializer.SerializeToElement(data, options),
    };

    internal ContentPresentation DeepClone() => new()
    {
        Kind = this.Kind,
        Data = this.Data?.Clone(),
    };

    /// <summary>
    /// A hash code of the data, for telling whether it changed.
    /// </summary>
    /// <remarks>
    /// Computed once per data, since every render of a message asks for it and computing means
    /// writing out the whole data.
    /// </remarks>
    internal int GetDataHashCode() => this.dataHashCode ??= this.Data is not { ValueKind: not JsonValueKind.Undefined } value
        ? 0
        : value.GetRawText().GetHashCode(StringComparison.Ordinal);
}