using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Databases.VectorStore;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.Databases;

public sealed class DatabaseClientProvider(RustService rustService, ILoggerFactory loggerFactory) : IDisposable
{
    /// <summary>
    /// How long a chat waits for the provenance store to open before it carries on without it.
    /// </summary>
    private static readonly TimeSpan PROVENANCE_STORE_PATIENCE = TimeSpan.FromSeconds(10);

    private readonly Dictionary<DatabaseRole, DatabaseClient> clients = new();
    private readonly Dictionary<DatabaseRole, SemaphoreSlim> locks = new();
    private readonly Lock locksLock = new();
    private readonly ILogger<DatabaseClientProvider> logger = loggerFactory.CreateLogger<DatabaseClientProvider>();
    private readonly ILogger<DatabaseClient> databaseClientLogger = loggerFactory.CreateLogger<DatabaseClient>();

    public async Task<DatabaseClient> GetClientAsync(DatabaseRole databaseRole, CancellationToken cancellationToken = default)
    {
        var databaseLock = this.GetLock(databaseRole);
        await databaseLock.WaitAsync(cancellationToken);
        try
        {
            if (this.clients.TryGetValue(databaseRole, out var cachedClient) && cachedClient.IsAvailable)
                return cachedClient;

            var client = await this.CreateClientAsync(databaseRole, cancellationToken);
            return this.CacheIfAvailable(databaseRole, client);
        }
        finally
        {
            databaseLock.Release();
        }
    }

    public async Task<DatabaseClient> RefreshClientAsync(DatabaseRole databaseRole, CancellationToken cancellationToken = default)
    {
        var databaseLock = this.GetLock(databaseRole);
        await databaseLock.WaitAsync(cancellationToken);
        try
        {
            var client = await this.CreateClientAsync(databaseRole, cancellationToken);
            return this.CacheIfAvailable(databaseRole, client);
        }
        finally
        {
            databaseLock.Release();
        }
    }

    public async Task<VectorStoreClient> GetVectorStoreAsync(CancellationToken cancellationToken = default)
    {
        var client = await this.GetClientAsync(DatabaseRole.VECTOR_STORE, cancellationToken);
        if (client is VectorStoreClient vectorStore)
            return vectorStore;

        return new NoVectorStoreClient(
            client.Name,
            "The configured database client does not support vector store operations.",
            client.Status);
    }

    public async Task<IndexStoreClient> GetIndexStoreAsync(CancellationToken cancellationToken = default)
    {
        var client = await this.GetClientAsync(DatabaseRole.INDEX_STORE, cancellationToken);
        if (client is IndexStoreClient indexStore)
            return indexStore;

        return new NoIndexStoreClient(
            client.Name,
            "The configured database client does not support local RAG index operations.",
            client.Status);
    }

    /// <summary>
    /// Gets the provenance store and waits for it as long as it takes.
    /// </summary>
    /// <remarks>
    /// For work in the background and for places which only show what the store holds. Whatever sending
    /// a message or answering it waits for uses TryGetProvenanceStoreAsync instead.
    /// </remarks>
    /// <param name="cancellationToken">Ends the wait when nobody needs the store anymore.</param>
    /// <returns>The provenance store, or a stand-in which stores and finds nothing when it is not available.</returns>
    public async Task<ProvenanceStoreClient> GetProvenanceStoreAsync(CancellationToken cancellationToken = default)
    {
        var client = await this.GetClientAsync(DatabaseRole.PROVENANCE_STORE, cancellationToken);
        if (client is ProvenanceStoreClient provenanceStore)
            return provenanceStore;

        return new NoProvenanceStoreClient(
            client.Name,
            "The configured database client does not support provenance operations.",
            client.Status);
    }

    /// <summary>
    /// Gets the provenance store for a chat, which waits for it only so long and then carries on without it.
    /// </summary>
    /// <remarks>
    /// For everything sending a message or answering it waits for: a database which does not open, e.g.,
    /// because something else locks it, must never keep a chat from going on. Code which the app's
    /// services do not create, such as a message, gets the store through ChatProvenance.GetStoreAsync,
    /// which ends up here.
    /// </remarks>
    /// <param name="cancellationToken">Ends the wait when nobody needs the store anymore; only then, this throws.</param>
    /// <returns>The provenance store, or null when it is not available or did not open in time.</returns>
    public Task<ProvenanceStoreClient?> TryGetProvenanceStoreAsync(CancellationToken cancellationToken = default) => TryOpenProvenanceStoreAsync(this.GetProvenanceStoreAsync, PROVENANCE_STORE_PATIENCE, this.logger, cancellationToken);

    /// <summary>
    /// Opens the provenance store, but waits for it only so long, and answers every failure with null.
    /// </summary>
    /// <remarks>
    /// On a thread of its own, since SQLite works synchronously behind its async methods: otherwise,
    /// the limit would only be checked once the database had answered. An attempt nobody waits for
    /// anymore is cancelled, or it would keep its place in the queue for the store and hold up later
    /// ones. A migration which began still finishes, see SqliteSchemaMigration, so the next attempt
    /// opens the store.
    /// </remarks>
    /// <param name="openStore">Opens the store.</param>
    /// <param name="patience">How long to wait.</param>
    /// <param name="logger">Notes why there is no store.</param>
    /// <param name="cancellationToken">Ends the wait when nobody needs the store anymore; only then, this throws.</param>
    /// <returns>The provenance store, or null when it is not available or did not open in time.</returns>
    internal static async Task<ProvenanceStoreClient?> TryOpenProvenanceStoreAsync(Func<CancellationToken, Task<ProvenanceStoreClient>> openStore, TimeSpan patience, ILogger logger, CancellationToken cancellationToken)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var attemptToken = attempt.Token;
        try
        {
            var store = await Task.Run(() => openStore(attemptToken), attemptToken).WaitAsync(patience, cancellationToken);
            return store is NoProvenanceStoreClient ? null : store;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The provenance store is not available to the chats.");
            return null;
        }
        finally
        {
            // Also when the caller cancelled: the wait may end, and the source be disposed, before the
            // cancellation reaches the attempt. An attempt which opened the store does not notice it.
            await attempt.CancelAsync();
        }
    }

    /// <summary>
    /// Builds the client which stands in for a database role that cannot serve right now.
    /// </summary>
    /// <remarks>
    /// Callers outside this namespace get their stand-in from here instead of naming the concrete
    /// type themselves, so a new role does not have to be spelled out in every one of them.
    /// </remarks>
    /// <param name="databaseRole">The role the stand-in has to fill.</param>
    /// <param name="name">The name to show for the database.</param>
    /// <param name="reason">Why the database is not available.</param>
    /// <param name="status">Whether the database is starting or unavailable.</param>
    /// <returns>A client which answers every operation without a database behind it.</returns>
    public static DatabaseClient CreateUnavailableClient(DatabaseRole databaseRole, string name, string? reason, DatabaseClientStatus status) => databaseRole switch
    {
        DatabaseRole.VECTOR_STORE => new NoVectorStoreClient(name, reason, status),
        DatabaseRole.INDEX_STORE => new NoIndexStoreClient(name, reason, status),
        DatabaseRole.PROVENANCE_STORE => new NoProvenanceStoreClient(name, reason, status),
        _ => new NoDatabaseClient(name, reason, status)
    };

    private DatabaseClient CacheIfAvailable(DatabaseRole databaseRole, DatabaseClient client)
    {
        if (!client.IsAvailable)
            return client;

        if (this.clients.TryGetValue(databaseRole, out var cachedClient))
        {
            if (IsSameClient(cachedClient, client))
            {
                client.Dispose();
                return cachedClient;
            }

            cachedClient.Dispose();
        }

        this.clients[databaseRole] = client;
        return client;
    }

    private SemaphoreSlim GetLock(DatabaseRole databaseRole)
    {
        lock (this.locksLock)
        {
            if (this.locks.TryGetValue(databaseRole, out var databaseLock))
                return databaseLock;

            databaseLock = new SemaphoreSlim(1, 1);
            this.locks[databaseRole] = databaseLock;
            return databaseLock;
        }
    }

    private async Task<DatabaseClient> CreateClientAsync(DatabaseRole databaseRole, CancellationToken cancellationToken) => databaseRole switch
    {
        DatabaseRole.VECTOR_STORE => await QdrantEdgeClientImplementation.CreateAsync(rustService, this.GetIndexStoreAsync, this.logger, this.databaseClientLogger, cancellationToken),
        DatabaseRole.INDEX_STORE => await SqliteIndexStoreClientImplementation.CreateAsync(this.logger, this.databaseClientLogger, cancellationToken),
        DatabaseRole.PROVENANCE_STORE => await SqliteProvenanceStoreClientImplementation.CreateAsync(this.logger, this.databaseClientLogger, cancellationToken),
        _ => new NoDatabaseClient(databaseRole.ToString(), "The requested database role is not supported.")
    };

    private static bool IsSameClient(DatabaseClient left, DatabaseClient right) =>
        left.IsAvailable
        && right.IsAvailable
        && left.CacheKey == right.CacheKey;

    public void Dispose()
    {
        foreach (var client in this.clients.Values)
            client.Dispose();

        foreach (var databaseLock in this.locks.Values)
            databaseLock.Dispose();
    }
}