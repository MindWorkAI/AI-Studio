using System.Text.Json.Serialization;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// The version of the format of a file of the agent team, read without the rest of the file.
/// </summary>
/// <remarks>
/// For a file which this version of AI Studio cannot read: it tells a file of a newer version from a damaged one.
/// </remarks>
public sealed class AgentFileVersion
{
    /// <summary>
    /// The version of the format the file was written in.
    /// </summary>
    [JsonRequired]
    public int FormatVersion { get; set; }
}