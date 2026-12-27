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

    public ContentBlock DeepClone(bool changeHideState = false, bool hideFromUser = true) => new()
    {
        Time = this.Time,
        ContentType = this.ContentType,
        Content = this.Content?.DeepClone(),
        Role = this.Role,
        HideFromUser = changeHideState ? hideFromUser : this.HideFromUser,
    };

    /// <summary>
    /// Clones this block for a place apart from its chat, e.g., the example conversation of a chat template.
    /// </summary>
    /// <remarks>
    /// Without anything which refers to the provenance store: its entries belong to the chat and are
    /// deleted with it. The passages of an answer stay behind, and every chat which receives an
    /// attached document reads it anew from its file, cf. FileAttachment.ProvenanceId. The stored
    /// calculation results of an answer stay behind as well, since their files belong to the chat.<br/><br/>
    ///
    /// A managed attachment, such as a transcript, becomes an ordinary attachment of its file: the file
    /// belongs to the chat, which deletes it whenever it deletes the attachment, or the chat. Should the
    /// file be gone later on, the clone shows that like for any other file. A document the AI loaded from
    /// the web stays behind: it came in under the restrictions of its chat, such as the confidence the
    /// chat required of its providers, which a chat template does not carry into the chats made from it.
    /// </remarks>
    public ContentBlock CloneApartFromChat(bool changeHideState = false, bool hideFromUser = true)
    {
        var clone = this.DeepClone(changeHideState, hideFromUser);
        if (clone.Content is ContentText text)
        {
            text.SourcePassages = [];
            text.StoredResults = [];
        }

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