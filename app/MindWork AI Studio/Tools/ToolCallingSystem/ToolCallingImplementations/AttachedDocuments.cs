namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// Which documents Read Web Page attaches whole to the question of the chat, see WebDocumentAttacher.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses these in its
/// configuration, and a user has one of them saved.<br/><br/>
/// ALL_DOCUMENTS is the default: a document which the AI read whole stays in the chat for the follow-up questions,
/// as a file the user attached would. An organization which does not want internal documents copied into the folders
/// of chats keeps them out with ONLY_PUBLIC_DOCUMENTS. Either way, a document is attached only when it fits the
/// context window of the model; otherwise the AI gets its beginning, as with OFF.
/// </remarks>
public enum AttachedDocuments
{
    /// <summary>
    /// Attach no documents: the AI gets the beginning of a document for the running answer only.
    /// </summary>
    OFF,

    /// <summary>
    /// Attach documents from public addresses only, not those of the services configured in AI Studio, see
    /// ReadWebPageTool.IsInternalAddress.
    /// </summary>
    ONLY_PUBLIC_DOCUMENTS,

    /// <summary>
    /// Attach every document which the tool may read.
    /// </summary>
    ALL_DOCUMENTS,
}