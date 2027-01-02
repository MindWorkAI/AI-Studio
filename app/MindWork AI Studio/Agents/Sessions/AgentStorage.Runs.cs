using System.Globalization;
using System.Text;
using System.Text.Json;

using AIStudio.Chat;

namespace AIStudio.Agents.Sessions;

public sealed partial class AgentStorage
{
    private const string RUNS_DIRECTORY_NAME = "runs";
    private const string REPORT_FILE_NAME = "report.md";
    private const string RESULT_FILE_NAME = "result.md";

    /// <summary>
    /// Stores the chat of an episode, in the format of every other chat.
    /// </summary>
    /// <remarks>
    /// A chat is stored again and again while the run goes on, so it does not wait for the disk as the other files do.
    /// </remarks>
    /// <param name="session">The session.</param>
    /// <param name="runId">The number of the run, from 1.</param>
    /// <param name="episodeNumber">The number of the episode within its run, from 1.</param>
    /// <param name="chat">The chat.</param>
    /// <param name="token">The cancellation token.</param>
    public Task StoreEpisodeAsync(AgentSession session, int runId, int episodeNumber, ChatThread chat, CancellationToken token = default) => this.WriteIntoAsync(session, directory =>
    {
        var path = GetEpisodePath(directory, runId, episodeNumber);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return AtomicFile.WriteJsonAsync(path, chat, WorkspaceBehaviour.JSON_OPTIONS, token);
    }, token);

    /// <summary>
    /// Loads the chat of an episode.
    /// </summary>
    /// <param name="key">The session.</param>
    /// <param name="runId">The number of the run, from 1.</param>
    /// <param name="episodeNumber">The number of the episode within its run, from 1.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The chat, or null when there is none which this version of AI Studio can read.</returns>
    public async Task<ChatThread?> TryLoadEpisodeAsync(AgentSessionKey key, int runId, int episodeNumber, CancellationToken token = default)
    {
        var gate = this.GetLock(key);
        await gate.WaitAsync(token);
        try
        {
            await using var stream = OpenForReading(GetEpisodePath(this.GetSessionDirectory(key), runId, episodeNumber));
            return await JsonSerializer.DeserializeAsync<ChatThread>(stream, WorkspaceBehaviour.JSON_OPTIONS, token);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "The chat of run {RunId}, episode {EpisodeNumber}, of the agent session '{SessionId}' cannot be read.", runId, episodeNumber, key.SessionId);
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Stores what a run reported, as its model wrote it.
    /// </summary>
    /// <remarks>
    /// For the user only: whatever goes on to another model has to pass the prompt injection filter first.
    /// </remarks>
    /// <param name="session">The session.</param>
    /// <param name="runId">The number of the run, from 1.</param>
    /// <param name="report">The report, in Markdown.</param>
    /// <param name="token">The cancellation token.</param>
    public Task StoreReportAsync(AgentSession session, int runId, string report, CancellationToken token = default) => this.WriteIntoAsync(session, directory =>
    {
        var runDirectory = GetRunDirectory(directory, runId);
        Directory.CreateDirectory(runDirectory);
        return WriteMarkdownAsync(Path.Join(runDirectory, REPORT_FILE_NAME), report, token);
    }, token);

    /// <summary>
    /// Reads what a run reported.
    /// </summary>
    /// <param name="key">The session.</param>
    /// <param name="runId">The number of the run, from 1.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The report, in Markdown, or null when there is none.</returns>
    public Task<string?> TryReadReportAsync(AgentSessionKey key, int runId, CancellationToken token = default) =>
        this.TryReadMarkdownAsync(key, Path.Join(GetRunDirectory(this.GetSessionDirectory(key), runId), REPORT_FILE_NAME), token);

    /// <summary>
    /// Stores what the team hands over to the user.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="result">The result, in Markdown.</param>
    /// <param name="token">The cancellation token.</param>
    public Task StoreResultAsync(AgentSession session, string result, CancellationToken token = default) =>
        this.WriteIntoAsync(session, directory => WriteMarkdownAsync(Path.Join(directory, RESULT_FILE_NAME), result, token), token);

    /// <summary>
    /// Reads what the team handed over to the user.
    /// </summary>
    /// <param name="key">The session.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result, in Markdown, or null when there is none yet.</returns>
    public Task<string?> TryReadResultAsync(AgentSessionKey key, CancellationToken token = default) =>
        this.TryReadMarkdownAsync(key, Path.Join(this.GetSessionDirectory(key), RESULT_FILE_NAME), token);

    private static string GetRunDirectory(string sessionDirectory, int runId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(runId, 1);
        return Path.Join(sessionDirectory, RUNS_DIRECTORY_NAME, runId.ToString(CultureInfo.InvariantCulture));
    }

    private static string GetEpisodePath(string sessionDirectory, int runId, int episodeNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(episodeNumber, 1);
        return Path.Join(GetRunDirectory(sessionDirectory, runId), $"episode-{episodeNumber.ToString("00", CultureInfo.InvariantCulture)}.json");
    }

    private static Task WriteMarkdownAsync(string path, string markdown, CancellationToken token) => AtomicFile.WriteTextAsync(path, markdown, new UTF8Encoding(false), token, flushToDisk: true);

    private async Task<string?> TryReadMarkdownAsync(AgentSessionKey key, string path, CancellationToken token)
    {
        var gate = this.GetLock(key);
        await gate.WaitAsync(token);
        try
        {
            return await File.ReadAllTextAsync(path, token);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "A text of the agent session '{SessionId}' cannot be read.", key.SessionId);
            return null;
        }
        finally
        {
            gate.Release();
        }
    }
}