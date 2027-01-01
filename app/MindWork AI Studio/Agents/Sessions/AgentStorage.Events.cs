using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace AIStudio.Agents.Sessions;

public sealed partial class AgentStorage
{
    private const string EVENTS_FILE_NAME = "events.jsonl";
    private const byte LINE_END = (byte)'\n';

    /// <summary>
    /// Adds an event to a session.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="sessionEvent">What happened.</param>
    /// <param name="token">The cancellation token.</param>
    public Task AppendEventAsync(AgentSession session, AgentSessionEvent sessionEvent, CancellationToken token = default) => this.WriteIntoAsync(session, async directory =>
    {
        // Others may read the file meanwhile, above all a backup:
        await using var stream = new FileStream(Path.Join(directory, EVENTS_FILE_NAME), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.Asynchronous);
        using var line = new MemoryStream();

        // A crash may have left half a line behind, which must not swallow this one:
        if (await EndsWithinLineAsync(stream, token))
            line.WriteByte(LINE_END);

        await JsonSerializer.SerializeAsync(line, sessionEvent, AgentModeJson.LINE_OPTIONS, token);
        line.WriteByte(LINE_END);

        stream.Seek(0, SeekOrigin.End);
        await stream.WriteAsync(line.GetBuffer().AsMemory(0, (int)line.Length), token);
    }, token);

    /// <summary>
    /// Goes through the events of a session, the oldest first.
    /// </summary>
    /// <remarks>
    /// Passes over a line which is no event, such as the half one which a crash left behind.
    /// </remarks>
    /// <param name="key">The session.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The events.</returns>
    public async IAsyncEnumerable<AgentSessionEvent> ReadEventsAsync(AgentSessionKey key, [EnumeratorCancellation] CancellationToken token = default)
    {
        var path = Path.Join(this.GetSessionDirectory(key), EVENTS_FILE_NAME);
        if (!File.Exists(path))
            yield break;

        var numUnreadableLines = 0;
        using var reader = new StreamReader(OpenForReading(path), Encoding.UTF8);
        while (await reader.ReadLineAsync(token) is { } line)
        {
            if (TryReadEvent(line) is { } sessionEvent)
                yield return sessionEvent;
            else
                numUnreadableLines++;
        }

        if (numUnreadableLines > 0)
            logger.LogWarning("The events of the agent session '{SessionId}' hold lines which are no events: {LineCount}", key.SessionId, numUnreadableLines);
    }

    private static AgentSessionEvent? TryReadEvent(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<AgentSessionEvent>(line, AgentModeJson.LINE_OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<bool> EndsWithinLineAsync(FileStream stream, CancellationToken token)
    {
        if (stream.Length is 0)
            return false;

        stream.Seek(-1, SeekOrigin.End);
        var lastByte = new byte[1];
        await stream.ReadExactlyAsync(lastByte, token);
        return lastByte[0] is not LINE_END;
    }
}