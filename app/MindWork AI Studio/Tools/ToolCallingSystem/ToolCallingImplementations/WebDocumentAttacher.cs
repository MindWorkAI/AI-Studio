using AIStudio.Chat;
using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// Keeps a document which Read Web Page or Read Paper read whole in its chat, as an attachment of the question, see ManagedWebDocumentAttachment.
/// </summary>
/// <remarks>
/// A document is attached only in a chat, where the next requests send it with the question, and only when its whole
/// text fits the room left in the context window of the model, see ContextWindowRoom. Its text, read and filtered once,
/// lies in the provenance store, so a chat without one keeps no document: every later request would read the file
/// again. The tool hands the attachment over with its result, see ToolExecutionResult.Attachments, and the chat
/// attaches it once the answer ends.
/// </remarks>
/// <param name="contextWindowRoom">Measures the room and counts the text.</param>
/// <param name="logger">Notes why a document could not be kept.</param>
/// <param name="getProvenanceStore">Gets the provenance store, or null when there is none; null for the one of the app, see ChatProvenance.GetStoreAsync. Tests pass one of their own.</param>
public sealed class WebDocumentAttacher(ContextWindowRoom contextWindowRoom, ILogger<WebDocumentAttacher> logger, Func<CancellationToken, Task<ProvenanceStoreClient?>>? getProvenanceStore = null)
{
    /// <summary>
    /// How many characters of a document are read at most for each token of room.
    /// </summary>
    /// <remarks>
    /// A token takes about four characters of prose and fewer of tables or code, so a text cut at twice that could
    /// never have fit. The bound keeps a document of millions of characters from being read into memory as a whole
    /// only to learn that it does not fit.
    /// </remarks>
    private const int CHARACTERS_PER_TOKEN = 8;

    /// <summary>
    /// Measures the room for a whole document in the chat of a call.
    /// </summary>
    /// <param name="context">The context of the call.</param>
    /// <param name="token">Ends the wait for the store and the count when nobody needs them anymore.</param>
    /// <returns>The tokens a document may take, or why no document can be attached: outside a chat, without a provenance store, without a known context window, or without any room.</returns>
    public async Task<DocumentRoom> MeasureRoomAsync(ToolExecutionContext context, CancellationToken token)
    {
        if (context.ChatThread.RuntimeComponent is not Components.CHAT)
            return DocumentRoom.None(DocumentNotAttachedReason.NOT_A_CHAT);

        if (await this.GetProvenanceStoreAsync(token) is null)
            return DocumentRoom.None(DocumentNotAttachedReason.NO_PROVENANCE_STORE);

        var measured = await contextWindowRoom.MeasureAsync(context, token);
        if (measured.Tokens is { } tokens)
            return tokens > 0 ? DocumentRoom.Of(tokens) : DocumentRoom.None(DocumentNotAttachedReason.NO_ROOM_LEFT);

        // Without a provider, nothing could be counted either:
        return DocumentRoom.None(measured.UnmeasuredBecause is UnmeasuredRoomReason.UNKNOWN_CONTEXT_WINDOW ? DocumentNotAttachedReason.UNKNOWN_CONTEXT_WINDOW : DocumentNotAttachedReason.NOT_COUNTED);
    }

    /// <summary>
    /// How many characters of a document are read when it may be attached whole.
    /// </summary>
    /// <param name="room">The room for the document, see MeasureRoomAsync.</param>
    /// <param name="toolLimit">The characters the tool returns of a document which it does not attach.</param>
    /// <returns>The characters, at least those of the tool.</returns>
    public static int MaxCharactersFor(int room, int toolLimit) => (int)Math.Clamp((long)room * CHARACTERS_PER_TOKEN, toolLimit, int.MaxValue);

    /// <summary>
    /// Whether the text of a document fits the room.
    /// </summary>
    /// <param name="context">The context of the call, with the provider whose tokenizer counts.</param>
    /// <param name="text">The whole text of the document.</param>
    /// <param name="room">The room for the document, see MeasureRoomAsync.</param>
    /// <param name="token">Ends the count when nobody needs it anymore.</param>
    /// <returns>True when the text fits; false when it does not, or could not be counted.</returns>
    public async Task<bool> FitsAsync(ToolExecutionContext context, string text, int room, CancellationToken token) =>
        await contextWindowRoom.CountAsync(context, text, token) is { } tokens && tokens <= room;

    /// <summary>
    /// Stages a downloaded document and stores its text for the chat.
    /// </summary>
    /// <remarks>
    /// Not cancellable: once the document fits, what was read is what the chat keeps, as with a file the user attached.
    /// The download is moved, not copied, so a caller deletes it only when this returns null. Nothing is left behind
    /// otherwise: a document which could not be stored loses its staged file, and the entry of a document whose chat
    /// never takes it is removed by the cleanup at the next start.
    /// </remarks>
    /// <param name="downloadedPath">The file the document was downloaded to, see RetrievedWebPage.DocumentPath.</param>
    /// <param name="extension">The extension of the document, see WebContentTypeClassifier.FindDocumentExtension.</param>
    /// <param name="sourceAddress">The address the AI asked for.</param>
    /// <param name="title">The title of the document, after the prompt injection filter.</param>
    /// <param name="text">The whole text of the document, after the prompt injection filter.</param>
    /// <param name="chatId">The chat which keeps the document.</param>
    /// <returns>The staged attachment with its stored text, or null when the document could not be kept.</returns>
    public async Task<ManagedWebDocumentAttachment?> AttachAsync(string downloadedPath, string extension, string sourceAddress, string title, string text, Guid chatId)
    {
        if (await this.GetProvenanceStoreAsync(CancellationToken.None) is not { } store)
            return null;

        ManagedWebDocumentAttachment? staged = null;
        try
        {
            staged = ManagedWebDocumentAttachment.CreateStaged(downloadedPath, extension, sourceAddress, title);
            var provenanceId = await store.StoreAsync(chatId, ProvenanceKind.ATTACHMENT, text, null, CancellationToken.None);
            if (provenanceId is not null)
                return staged with { ProvenanceId = provenanceId };

            logger.LogWarning("The text of a document the AI read could not be stored, so the chat does not keep the document.");
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "A document the AI read could not be kept for its chat.");
        }

        if (staged is not null)
            ManagedAttachment.TryDeleteOwnedFile(staged, chatId);

        return null;
    }

    private Task<ProvenanceStoreClient?> GetProvenanceStoreAsync(CancellationToken token) => (getProvenanceStore ?? ChatProvenance.GetStoreAsync)(token);
}