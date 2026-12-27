using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Chat;

/// <summary>
/// Keeps what chats received in the provenance store in step with the chats themselves: it goes
/// when its chat goes, and it comes along when its chat is copied.
/// </summary>
/// <remarks>
/// Called from the places which delete or copy chats. Nothing here may stop them: a chat is
/// deleted or copied either way, and what the store keeps too long is removed by the cleanup at
/// the next start, see ProvenanceCleanup.
/// </remarks>
public static class ChatProvenance
{
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(ChatProvenance));

    /// <summary>
    /// How long a chat waits for the store to open before it carries on without it.
    /// </summary>
    private static readonly TimeSpan STORE_PATIENCE = TimeSpan.FromSeconds(10);

    /// <param name="thread">The chat.</param>
    extension(ChatThread thread)
    {
        /// <summary>
        /// Collects the entries of the provenance store which a chat refers to.
        /// </summary>
        /// <remarks>
        /// The passages of its answers, the documents and images attached to its messages, and those
        /// attached to the message being written, which may come from a message sent before, e.g., one
        /// being edited, together with the texts a preview read of them.
        /// </remarks>
        /// <returns>The ids of the entries.</returns>
        public IReadOnlySet<Guid> CollectProvenanceIds()
        {
            var provenanceIds = new HashSet<Guid>();
            foreach (var block in thread.Blocks)
            {
                if (block.Content is ContentText text)
                    provenanceIds.UnionWith(text.SourcePassages.Select(passage => passage.ProvenanceId).OfType<Guid>());

                if (block.Content is not null)
                    provenanceIds.UnionWith(block.Content.FileAttachments.SelectMany(IdsOf));
            }

            provenanceIds.UnionWith(thread.Draft.FileAttachments.SelectMany(IdsOf));
            provenanceIds.UnionWith(thread.Draft.PreviewedTexts.Select(text => text.ProvenanceId));
            return provenanceIds;
        }
    }

    /// <summary>
    /// The entries an attachment refers to: its text, and for an image also what it contributes to its message.
    /// </summary>
    private static IEnumerable<Guid> IdsOf(FileAttachment attachment) => new[] { attachment.ProvenanceId, (attachment as FileAttachmentImage)?.AnswerProvenanceId }.OfType<Guid>();

    /// <summary>
    /// Deletes what the given chats received from the provenance store, for chats which were deleted.
    /// </summary>
    /// <param name="chatIds">The deleted chats.</param>
    public static async Task ForgetChatsAsync(IReadOnlyCollection<Guid> chatIds)
    {
        if (chatIds.Count is 0 || await GetStoreAsync() is not { } store)
            return;

        try
        {
            var deleted = await store.DeleteChatsAsync(chatIds, CancellationToken.None);
            if (deleted > 0)
                LOGGER.LogInformation("Deleted {Count} provenance entries of {ChatCount} deleted chats.", deleted, chatIds.Count);
        }
        catch (Exception exception)
        {
            LOGGER.LogWarning(exception, "Failed to delete the provenance entries of {ChatCount} deleted chats. The next start removes them.", chatIds.Count);
        }
    }

    /// <summary>
    /// Copies what a chat received to its copy, which refers to the same entries.
    /// </summary>
    /// <param name="sourceChatId">The chat which was copied.</param>
    /// <param name="targetChatId">The copy.</param>
    public static async Task CopyChatAsync(Guid sourceChatId, Guid targetChatId)
    {
        if (await GetStoreAsync() is not { } store)
            return;

        try
        {
            await store.CopyChatAsync(sourceChatId, targetChatId, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LOGGER.LogWarning(exception, "Failed to copy the provenance entries of the chat '{SourceChatId}' to its copy '{TargetChatId}'. The copy shows them as long as the original keeps them.", sourceChatId, targetChatId);
        }
    }

    /// <summary>
    /// Gets the provenance store for chats and their messages, or nothing when there is none to use.
    /// </summary>
    /// <remarks>
    /// The one way to the store for code which the app's services do not create, such as a chat or a
    /// message, and for everything a chat must not wait for without a limit, such as sending a message.
    /// Other components and services get the DatabaseClientProvider injected instead. It never
    /// throws unless it is cancelled: there is no store while the app has not started its services,
    /// e.g., in a test, or when the store is not available or does not open in time. Every caller
    /// carries on without it then.
    /// </remarks>
    /// <param name="token">Ends the wait for the store when nobody needs it anymore.</param>
    /// <returns>The provenance store, or null when there is none.</returns>
    internal static Task<ProvenanceStoreClient?> GetStoreAsync(CancellationToken token = default) => TryOpenStoreAsync(OpenStoreOfAppAsync, STORE_PATIENCE, token);

    /// <summary>
    /// Opens the store of the app, or returns null while the app has not started its services.
    /// </summary>
    private static async Task<ProvenanceStoreClient?> OpenStoreOfAppAsync(CancellationToken token)
    {
        // Declared as never null, but it is null until the app has started its services:
        // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
        if (Program.SERVICE_PROVIDER?.GetService<DatabaseClientProvider>() is not { } databaseClientProvider)
            return null;

        return await databaseClientProvider.GetProvenanceStoreAsync(token);
    }

    /// <summary>
    /// Opens the provenance store like OpenStoreAsync, but answers every failure with null.
    /// </summary>
    /// <param name="openStore">Opens the store, or returns null when there is none.</param>
    /// <param name="patience">How long to wait.</param>
    /// <param name="token">Ends the wait when nobody needs the store anymore; only then, this throws.</param>
    /// <returns>The provenance store, or null when it is not available or did not open in time.</returns>
    internal static async Task<ProvenanceStoreClient?> TryOpenStoreAsync(Func<CancellationToken, Task<ProvenanceStoreClient?>> openStore, TimeSpan patience, CancellationToken token)
    {
        try
        {
            return await OpenStoreAsync(openStore, patience, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
        {
            LOGGER.LogWarning(exception, "The provenance store is not available to the chats.");
            return null;
        }
    }

    /// <summary>
    /// Opens the provenance store, but waits for it only so long.
    /// </summary>
    /// <remarks>
    /// On a thread of its own, since SQLite works synchronously behind its async methods: otherwise,
    /// the limit would only be checked once the database had answered. An attempt nobody waits for
    /// anymore is cancelled, or it would keep its place in the queue for the store and hold up later
    /// ones. A migration which began still finishes, see SqliteSchemaMigration, so the next attempt
    /// opens the store.
    /// </remarks>
    /// <param name="openStore">Opens the store, or returns null when there is none.</param>
    /// <param name="patience">How long to wait.</param>
    /// <param name="token">Ends the wait when nobody needs the store anymore.</param>
    /// <returns>The provenance store, or null when it is not available.</returns>
    /// <exception cref="TimeoutException">The store did not open in time.</exception>
    internal static async Task<ProvenanceStoreClient?> OpenStoreAsync(Func<CancellationToken, Task<ProvenanceStoreClient?>> openStore, TimeSpan patience, CancellationToken token)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
        var attemptToken = attempt.Token;
        try
        {
            var store = await Task.Run(() => openStore(attemptToken), attemptToken).WaitAsync(patience, token);
            return store is NoProvenanceStoreClient ? null : store;
        }
        catch
        {
            await attempt.CancelAsync();
            throw;
        }
    }
}