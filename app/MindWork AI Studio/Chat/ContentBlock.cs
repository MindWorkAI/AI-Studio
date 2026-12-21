using System.Text.Json.Serialization;

namespace AIStudio.Chat;

/// <summary>
/// A block of content in a chat thread. Might be any type of content, e.g., text, image, voice, etc.
/// </summary>
public class ContentBlock
{
    /// <summary>
    /// Time when the content block was created.
    /// </summary>
    public DateTimeOffset Time { get; set; }
    
    /// <summary>
    /// Type of the content block, e.g., text, image, voice, etc.
    /// </summary>
    public ContentType ContentType { get; set; } = ContentType.NONE;
    
    /// <summary>
    /// The content of the block.
    /// </summary>
    public IContent? Content { get; set; }

    /// <summary>
    /// The role of the content block in the chat thread, e.g., user, AI, etc.
    /// </summary>
    public ChatRole Role { get; set; } = ChatRole.NONE;

    /// <summary>
    /// Should the content block be hidden from the user?
    /// </summary>
    public bool HideFromUser { get; set; }

    /// <summary>
    /// What the chat this message was taken from demanded, or null for a message which comes from no such chat.
    /// </summary>
    /// <remarks>
    /// Only a message which left its chat carries this, such as one in the example conversation of a
    /// chat template made from a chat: the message may hold whatever that chat read, e.g., a mail, and
    /// nobody can tell which part of it does. Every chat started with the template demands this, as
    /// long as the template keeps the message, see ChatTemplate.CollectRestrictions. Inside a chat, the
    /// chat itself keeps what it demands, see ChatThread.CaptureRestrictions, and this adds nothing.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChatRestrictions? OriginRestrictions { get; set; }

    public ContentBlock DeepClone(bool changeHideState = false, bool hideFromUser = true) => new()
    {
        Time = this.Time,
        ContentType = this.ContentType,
        Content = this.Content?.DeepClone(),
        Role = this.Role,
        HideFromUser = changeHideState ? hideFromUser : this.HideFromUser,
        OriginRestrictions = this.OriginRestrictions,
    };

    /// <summary>
    /// Clones this block for a place apart from its chat, e.g., the example conversation of a chat template.
    /// </summary>
    /// <remarks>
    /// Without anything which refers to the provenance store: its entries belong to the chat and are
    /// deleted with it. The passages of an answer stay behind, and every chat which receives an
    /// attached document reads it anew from its file, cf. FileAttachment.ProvenanceId.<br/><br/>
    ///
    /// The clone carries what its chat demands, see OriginRestrictions, since its content may hold
    /// whatever the chat read. The chat demands everything a message it got from elsewhere carried, so
    /// that replaces what the message carried before.<br/><br/>
    ///
    /// A managed attachment, such as a transcript, becomes an ordinary attachment of its file: the file
    /// belongs to the chat, which deletes it whenever it deletes the attachment, or the chat. Should the
    /// file be gone later on, the clone shows that like for any other file. A document the AI loaded from
    /// the web stays behind.
    /// </remarks>
    /// <param name="restrictionsOfChat">What the chat of this block demands, see ChatThread.CaptureRestrictions.</param>
    /// <param name="changeHideState">Whether the clone gets the given hide state instead of the one of this block.</param>
    /// <param name="hideFromUser">The hide state of the clone, when it changes.</param>
    public ContentBlock CloneApartFromChat(ChatRestrictions restrictionsOfChat, bool changeHideState = false, bool hideFromUser = true)
    {
        var clone = this.DeepClone(changeHideState, hideFromUser);
        clone.OriginRestrictions = restrictionsOfChat.DemandsAnything ? restrictionsOfChat : null;
        if (clone.Content is ContentText text)
            text.SourcePassages = [];

        if (clone.Content is not null)
            clone.Content.FileAttachments = clone.Content.FileAttachments.Where(attachment => attachment is not ManagedWebDocumentAttachment).Select(ApartFromChat).ToList();

        return clone;
    }

    /// <summary>
    /// The attachment for a place apart from its chat, see CloneApartFromChat.
    /// </summary>
    private static FileAttachment ApartFromChat(FileAttachment attachment) => attachment is ManagedAttachment managed
        ? new FileAttachment(managed.Type, managed.FileName, managed.FilePath, managed.FileSizeBytes)
        : attachment.WithoutStoredText();
}