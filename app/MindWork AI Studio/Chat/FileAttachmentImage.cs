using System.Text.Json.Serialization;

namespace AIStudio.Chat;

public record FileAttachmentImage(string FileName, string FilePath, long FileSizeBytes) : FileAttachment(FileAttachmentType.IMAGE, FileName, FilePath, FileSizeBytes), IImageSource
{
    /// <summary>
    /// The type of the image source.
    /// </summary>
    /// <remarks>
    /// Is the image source a URL, a local file path, a base64 string, etc.?
    /// </remarks>
    public ContentImageSource SourceType { get; set; } = ContentImageSource.LOCAL_PATH;

    /// <summary>
    /// The image source.
    /// </summary>
    /// <remarks>
    /// An attached image is a file, so its source is the path of that file. It is not stored a second
    /// time: the stored file path is relative when the image lies below the data directory, and the
    /// source has to follow it when the chat is read again, on whatever computer that happens.
    /// </remarks>
    [JsonIgnore]
    public string Source { get; set; } = FilePath;

    /// <summary>
    /// The entry of the provenance store which holds what the image contributes to its message, or null when nobody asked
    /// for it, or it could not be stored.
    /// </summary>
    /// <remarks>
    /// Apart from the description of the image, see ProvenanceId: whoever wrote this answer read the message as well. So it
    /// belongs to the text of the message and goes when the user edits that, see WithoutAnswer, and a web address in it
    /// never counts as given to the model, see AttachedImageText.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AnswerProvenanceId { get; set; }

    /// <summary>
    /// The same image without the answer to its message, for a message whose text may change.
    /// </summary>
    public FileAttachmentImage WithoutAnswer() => this with { AnswerProvenanceId = null };

    /// <inheritdoc />
    public override FileAttachment WithoutStoredText() => this with { ProvenanceId = null, Version = null, AnswerProvenanceId = null };

    /// <inheritdoc />
    public override FileAttachment Normalize() => base.Normalize() switch
    {
        FileAttachmentImage image => image with { AnswerProvenanceId = this.AnswerProvenanceId },
        var attachment => attachment,
    };

    /// <inheritdoc />
    public override FileAttachment WithFilePath(string filePath) => new FileAttachmentImage(this.FileName, filePath, this.FileSizeBytes)
    {
        SourceType = this.SourceType,
        Source = this.SourceType is ContentImageSource.LOCAL_PATH ? filePath : this.Source,
        ProvenanceId = this.ProvenanceId,
        Version = this.Version,
        AnswerProvenanceId = this.AnswerProvenanceId,
    };
}