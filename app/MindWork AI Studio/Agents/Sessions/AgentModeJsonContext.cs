using System.Text.Json.Serialization;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// The contracts with which System.Text.Json reads and writes the files of the agent team, built at compile time.
/// </summary>
/// <remarks>
/// The chats of the runs are not among them: they are written like every other chat, see ChatJsonContext.
/// </remarks>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(AgentWorkspace))]
[JsonSerializable(typeof(AgentSession))]
[JsonSerializable(typeof(AgentSessionEvent))]
[JsonSerializable(typeof(AgentFileVersion))]
[JsonSerializable(typeof(AgentMaterial))]
[JsonSerializable(typeof(List<AgentMaterialPassage>))]
internal sealed partial class AgentModeJsonContext : JsonSerializerContext;