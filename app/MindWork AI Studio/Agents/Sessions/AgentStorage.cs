using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// Stores the sessions of the agent team as files below the data directory.
/// </summary>
/// <remarks>
/// Each session has a folder of its own, with everything which belongs to it:
/// <code>
/// agentWorkspaces/&lt;workspace&gt;/workspace.json
/// agentWorkspaces/&lt;workspace&gt;/&lt;session&gt;/session.json               the task, its plan, and how far it has got
/// agentWorkspaces/&lt;workspace&gt;/&lt;session&gt;/events.jsonl              what happened, one line each, only ever added to
/// agentWorkspaces/&lt;workspace&gt;/&lt;session&gt;/runs/1/episode-01.json    the chats of the runs
/// agentWorkspaces/&lt;workspace&gt;/&lt;session&gt;/runs/1/report.md          what a run reported
/// agentWorkspaces/&lt;workspace&gt;/&lt;session&gt;/materials/m1.md          what is too long for the models, see AgentMaterialStore
/// agentWorkspaces/&lt;workspace&gt;/&lt;session&gt;/result.md                 what the team hands over
/// </code>
/// Every path follows from IDs and numbers, and none is stored, so a backup works on another computer as well.<br/><br/>
///
/// Whoever writes something the session refers to, writes that first and the session afterward; a reader copes with a file
/// which is missing. Writing takes the session itself instead of its key, because a session of a newer version is never
/// written to, see AgentSession.IsReadOnly. One lock per session keeps its parallel runs apart.
/// </remarks>
/// <param name="logger">The logger.</param>
/// <param name="storageOptions">Overrides the data directory, for tests.</param>
public sealed partial class AgentStorage(ILogger<AgentStorage> logger, AgentStorageOptions? storageOptions = null)
{
    /// <summary>
    /// The name of the folder below the data directory.
    /// </summary>
    public const string ROOT_DIRECTORY_NAME = "agentWorkspaces";

    private const string WORKSPACE_FILE_NAME = "workspace.json";
    private const string SESSION_FILE_NAME = "session.json";
    private const string OUTPUT_DIRECTORY_NAME = "output";
    private const int BUFFER_SIZE = 65_536;

    private readonly ConcurrentDictionary<AgentSessionKey, SemaphoreSlim> sessionLocks = [];
    private readonly SemaphoreSlim preparationLock = new(1, 1);
    private volatile bool isPrepared;

    private string RootDirectory => Path.Join(storageOptions?.DataDirectory ?? SettingsManager.DataDirectory ?? throw new InvalidOperationException("The data directory is not known yet."), ROOT_DIRECTORY_NAME);

    /// <summary>
    /// Stores a new session.
    /// </summary>
    /// <param name="session">The session. Its key must not be in use.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task CreateSessionAsync(AgentSession session, CancellationToken token = default)
    {
        ThrowWhenReadOnly(session);
        await this.PrepareAsync(token);
        await this.CreateWorkspaceAsync(session.Key.WorkspaceId, token);

        var gate = this.GetLock(session.Key);
        await gate.WaitAsync(token);
        try
        {
            var directory = this.GetSessionDirectory(session.Key);
            if (Directory.Exists(directory))
                throw new IOException($"There is already a session with the ID '{session.Key.SessionId}'.");

            Directory.CreateDirectory(directory);
            session.CreatedAt = DateTimeOffset.UtcNow;
            await WriteSessionAsync(session, directory, token);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Stores a session again.
    /// </summary>
    /// <remarks>
    /// The caller makes sure that nobody changes the session meanwhile. A session which was deleted does not come back.
    /// </remarks>
    /// <param name="session">The session.</param>
    /// <param name="token">The cancellation token.</param>
    public Task StoreSessionAsync(AgentSession session, CancellationToken token = default) =>
        this.WriteIntoAsync(session, directory => WriteSessionAsync(session, directory, token), token);

    /// <summary>
    /// Loads a session, and tells why when that fails.
    /// </summary>
    /// <param name="key">The session to load.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The session, or the reason why there is none.</returns>
    public async Task<AgentSessionLoadResult> LoadSessionAsync(AgentSessionKey key, CancellationToken token = default)
    {
        var path = Path.Join(this.GetSessionDirectory(key), SESSION_FILE_NAME);
        var gate = this.GetLock(key);
        await gate.WaitAsync(token);
        try
        {
            if (!File.Exists(path))
                return new(key, AgentSessionLoadStatus.NOT_FOUND);

            if (await ReadJsonAsync<AgentSession>(path, token) is not { } session)
                return new(key, AgentSessionLoadStatus.UNREADABLE);

            session.Key = key;
            LimitFoldersToReading(session);
            return new(key, AgentSessionLoadStatus.LOADED, session);
        }
        catch (JsonException exception)
        {
            var status = await IsOfNewerVersionAsync(path, token) ? AgentSessionLoadStatus.NEEDS_NEWER_VERSION : AgentSessionLoadStatus.UNREADABLE;
            logger.LogWarning(exception, "The agent session '{SessionId}' cannot be read: {Status}", key.SessionId, status);
            return new(key, status);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The agent session '{SessionId}' cannot be opened.", key.SessionId);
            return new(key, AgentSessionLoadStatus.UNREADABLE);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Goes through the sessions of a workspace, in no particular order.
    /// </summary>
    /// <remarks>
    /// A session which nobody can read is among them, and so is a folder whose session is gone: it may hold what the user
    /// wants to have deleted.
    /// </remarks>
    /// <param name="workspaceId">The ID of the workspace.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The sessions, or the reasons why they could not be loaded.</returns>
    public async IAsyncEnumerable<AgentSessionLoadResult> ListSessionsAsync(Guid workspaceId, [EnumeratorCancellation] CancellationToken token = default)
    {
        await this.PrepareAsync(token);
        var workspaceDirectory = this.GetWorkspaceDirectory(workspaceId);
        if (!Directory.Exists(workspaceDirectory))
            yield break;

        foreach (var directory in Directory.EnumerateDirectories(workspaceDirectory))
        {
            if (!Guid.TryParseExact(Path.GetFileName(directory), "D", out var sessionId))
                continue;

            var result = await this.LoadSessionAsync(new(workspaceId, sessionId), token);
            if (result.Status is not AgentSessionLoadStatus.NOT_FOUND || Directory.Exists(directory))
                yield return result;
        }
    }

    /// <summary>
    /// Deletes a session with everything in its folder, also one which only a newer version of AI Studio can read.
    /// </summary>
    /// <remarks>
    /// Stop its runs before: what they write afterward fails.
    /// </remarks>
    /// <param name="key">The session to delete. One which is not there is fine.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task DeleteSessionAsync(AgentSessionKey key, CancellationToken token = default)
    {
        var gate = this.GetLock(key);
        await gate.WaitAsync(token);
        try
        {
            var directory = this.GetSessionDirectory(key);
            if (Directory.Exists(directory))
                await Task.Run(() => Directory.Delete(directory, recursive: true), CancellationToken.None);
        }
        finally
        {
            gate.Release();

            // Not disposed, since somebody may still wait for it:
            this.sessionLocks.TryRemove(key, out _);
        }
    }

    /// <summary>
    /// The folder of a session.
    /// </summary>
    /// <param name="key">The session.</param>
    /// <returns>The full path.</returns>
    internal string GetSessionDirectory(AgentSessionKey key) => Path.Join(this.GetWorkspaceDirectory(key.WorkspaceId), key.SessionId.ToString("D"));

    /// <summary>
    /// The folder for the files which the team writes in a session, see FileWriteScope.OwnFolder. It exists once the first file was written.
    /// </summary>
    /// <param name="key">The session.</param>
    /// <returns>The full path.</returns>
    public string GetOutputDirectory(AgentSessionKey key) => Path.Join(this.GetSessionDirectory(key), OUTPUT_DIRECTORY_NAME);

    /// <summary>
    /// Writes something into the folder of a session, while nobody else does.
    /// </summary>
    /// <param name="session">The session, which has to be stored already.</param>
    /// <param name="write">Writes it, given the folder of the session.</param>
    /// <param name="token">The cancellation token.</param>
    internal async Task WriteIntoAsync(AgentSession session, Func<string, Task> write, CancellationToken token)
    {
        ThrowWhenReadOnly(session);
        await this.PrepareAsync(token);

        var gate = this.GetLock(session.Key);
        await gate.WaitAsync(token);
        try
        {
            var directory = this.GetSessionDirectory(session.Key);
            if (!File.Exists(Path.Join(directory, SESSION_FILE_NAME)))
                throw new DirectoryNotFoundException($"There is no session with the ID '{session.Key.SessionId}'.");

            await write(directory);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Opens a file of a session for reading, so that others may go on writing and a backup may copy it.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The stream.</returns>
    internal static FileStream OpenForReading(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <summary>
    /// Reads a JSON file of a session.
    /// </summary>
    /// <typeparam name="T">The type of its value.</typeparam>
    /// <param name="path">The full path of the file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The value.</returns>
    internal static async Task<T?> ReadJsonAsync<T>(string path, CancellationToken token) where T : class
    {
        await using var stream = OpenForReading(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, AgentModeJson.OPTIONS, token);
    }

    private static async Task<bool> IsOfNewerVersionAsync(string path, CancellationToken token)
    {
        try
        {
            return await ReadJsonAsync<AgentFileVersion>(path, token) is { FormatVersion: > AgentSession.CURRENT_FORMAT_VERSION };
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Task WriteSessionAsync(AgentSession session, string directory, CancellationToken token)
    {
        LimitFoldersToReading(session);
        session.FormatVersion = AgentSession.CURRENT_FORMAT_VERSION;
        session.UpdatedAt = DateTimeOffset.UtcNow;

        // A session may be the work of hours, so a power failure must not take it away:
        return AtomicFile.WriteJsonAsync(Path.Join(directory, SESSION_FILE_NAME), session, AgentModeJson.OPTIONS, token, flushToDisk: true);
    }

    private static void LimitFoldersToReading(AgentSession session)
    {
        foreach (var folder in session.Folders)
            folder.Access = ChatFolderAccess.READ;
    }

    private static void ThrowWhenReadOnly(AgentSession session)
    {
        if (session.IsReadOnly)
            throw new InvalidOperationException($"A newer version of AI Studio stored the session '{session.Key.SessionId}', so this one must not write to it.");
    }

    private string GetWorkspaceDirectory(Guid workspaceId) => Path.Join(this.RootDirectory, workspaceId.ToString("D"));

    private SemaphoreSlim GetLock(AgentSessionKey key) => this.sessionLocks.GetOrAdd(key, _ => new(1, 1));

    private async Task CreateWorkspaceAsync(Guid workspaceId, CancellationToken token)
    {
        await this.preparationLock.WaitAsync(token);
        try
        {
            var directory = this.GetWorkspaceDirectory(workspaceId);
            var path = Path.Join(directory, WORKSPACE_FILE_NAME);
            if (File.Exists(path))
                return;

            Directory.CreateDirectory(directory);
            await AtomicFile.WriteJsonAsync(path, new AgentWorkspace(), AgentModeJson.OPTIONS, token, flushToDisk: true);
        }
        finally
        {
            this.preparationLock.Release();
        }
    }

    /// <summary>
    /// Removes what a crash left behind, once before anything else is written.
    /// </summary>
    /// <remarks>
    /// Creates no folder, so that whoever never used the agent team does not get one.
    /// </remarks>
    private async Task PrepareAsync(CancellationToken token)
    {
        if (this.isPrepared)
            return;

        await this.preparationLock.WaitAsync(token);
        try
        {
            if (this.isPrepared)
                return;

            if (Directory.Exists(this.RootDirectory))
                await Task.Run(this.DeleteTemporaryFiles, token);

            this.isPrepared = true;
        }
        finally
        {
            this.preparationLock.Release();
        }
    }

    private void DeleteTemporaryFiles()
    {
        try
        {
            AtomicFile.DeleteTemporaryFiles(this.RootDirectory, logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not remove the temporary files of the agent team.");
        }
    }
}