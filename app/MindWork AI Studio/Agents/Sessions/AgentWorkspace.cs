using System.Text.Json.Serialization;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// A workspace of the agent team, which holds its sessions.
/// </summary>
/// <remarks>
/// Its ID is the name of its folder, see AgentStorage, so the file does not repeat it.
/// </remarks>
public sealed class AgentWorkspace
{
    /// <summary>
    /// The version of the format in which this version of AI Studio writes a workspace.
    /// </summary>
    /// <remarks>
    /// Whoever changes the format raises it, also when a property is merely added: an older version would lose that
    /// property when it stores the file again, so it only reads what has a higher version.
    /// </remarks>
    public const int CURRENT_FORMAT_VERSION = 1;

    /// <summary>
    /// The workspace which every session belongs to as long as users cannot create workspaces of their own.
    /// </summary>
    public static readonly Guid DEFAULT_WORKSPACE_ID = Guid.Parse("f4cfdccd-3ec1-4f9a-890f-f8ad4e103ad6");

    /// <summary>
    /// The version of the format the file was written in.
    /// </summary>
    [JsonRequired]
    public int FormatVersion { get; set; } = CURRENT_FORMAT_VERSION;

    /// <summary>
    /// The name the user gave the workspace. Empty for the default workspace, whose name the app shows in its own language.
    /// </summary>
    public string Name { get; set; } = string.Empty;
}