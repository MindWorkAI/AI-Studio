namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// Why Read Web Page or Read Paper did not attach a document it read to the chat, see WebDocumentAttacher.
/// </summary>
/// <remarks>
/// Only the log names the reason. The model gets the document cut at the limit of the tool, as without attaching, and
/// learns of a document which does not fit. Read Paper returns a part of the paper then, and tells where to read on.
/// </remarks>
public enum DocumentNotAttachedReason
{
    /// <summary>
    /// The settings attach no documents, or read none.
    /// </summary>
    SWITCHED_OFF,

    /// <summary>
    /// The tool runs outside a chat, such as in an assistant, which makes its messages anew with every run.
    /// </summary>
    NOT_A_CHAT,

    /// <summary>
    /// There is no provenance store to keep the text of the document, so every later request would read the file again.
    /// </summary>
    NO_PROVENANCE_STORE,

    /// <summary>
    /// Nobody stated the context window of the model, so nobody knows whether the document fits.
    /// </summary>
    UNKNOWN_CONTEXT_WINDOW,

    /// <summary>
    /// The conversation could not be counted, so nobody knows whether the document fits.
    /// </summary>
    NOT_COUNTED,

    /// <summary>
    /// The conversation fills the context window up to the share from which AI Studio asks before it sends.
    /// </summary>
    NO_ROOM_LEFT,

    /// <summary>
    /// The document came from an internal address, and the settings attach only documents from public ones.
    /// </summary>
    INTERNAL_DOCUMENT,

    /// <summary>
    /// Neither the name of the file, nor the address, nor the media type names a known document format.
    /// </summary>
    NO_DOCUMENT_EXTENSION,

    /// <summary>
    /// The document holds no readable text.
    /// </summary>
    EMPTY,

    /// <summary>
    /// The document was longer than its room allows, so reading stopped before its end.
    /// </summary>
    CUT_WHILE_READ,

    /// <summary>
    /// The whole text of the document is larger than the room left in the context window.
    /// </summary>
    DOES_NOT_FIT,

    /// <summary>
    /// The document could not be kept for the chat, e.g., because its file or its text could not be stored.
    /// </summary>
    NOT_STORED,
}