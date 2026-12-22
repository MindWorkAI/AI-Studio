namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// What sort of content a chat received, apart from its messages.
/// </summary>
/// <remarks>
/// Stored by name, like the kinds of mail parts in the index: a new member may then go anywhere
/// in this list, and the database reads on its own.
/// </remarks>
public enum ProvenanceKind
{
    /// <summary>
    /// The content of a file the user attached to a message. For an image, the texts the AI gets
    /// instead of it: its description, and what it contributes to the message.
    /// </summary>
    ATTACHMENT,

    /// <summary>
    /// A passage a data source handed to the AI: a local one or an ERI server, through the classic
    /// process or the semantic search. Also a part of a file which a tool of the collection "files"
    /// read or found for the AI, see FilePassages.
    /// </summary>
    DATA_SOURCE_PASSAGE,

    /// <summary>
    /// A mail, or a part of one, which the AI received from a mailbox.
    /// </summary>
    MAIL,

    /// <summary>
    /// A web page the AI received, e.g., which a tool read for it.
    /// </summary>
    WEB_PAGE,
}