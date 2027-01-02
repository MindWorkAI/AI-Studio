using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// One file which a tool call wrote onto the computer of the user.
/// </summary>
/// <remarks>
/// Stored with the answer, see ToolInvocationTrace.WrittenFiles, so the user still finds the file after the chat was
/// reloaded. Size and time say how the tool left the file: as long as both still match, nobody changed it since.
/// </remarks>
public sealed record WrittenFile
{
    /// <summary>
    /// The full path of the file, as the user knows it. It is stored as it is, since the file belongs to the user. Only a
    /// file which AI Studio keeps itself, such as one in the folder of an agent session, is stored relative to the data folder.
    /// </summary>
    [JsonConverter(typeof(DataDirectoryRelativePathConverter))]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// The size of the whole file after the call, in bytes.
    /// </summary>
    public long SizeBytes { get; set; }

    /// <summary>
    /// When the file system says the file was changed, right after the call.
    /// </summary>
    public DateTimeOffset LastWriteUtc { get; set; }

    /// <summary>
    /// Whether everything in the file came from the AI in this chat, so that nothing of the user is in it.
    /// </summary>
    /// <remarks>
    /// So it is after a call which created or replaced the file, and after one which added to such a file while nobody
    /// had changed it. It is not after a call which added to a file of the user.
    /// </remarks>
    public bool IsByAIAlone { get; set; }
}