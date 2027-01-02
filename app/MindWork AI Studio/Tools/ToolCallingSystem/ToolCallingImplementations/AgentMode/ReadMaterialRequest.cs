using AIStudio.Agents.Sessions;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// What a call of read_material asks for.
/// </summary>
/// <param name="SessionKey">The session of the run.</param>
/// <param name="Material">The material, which the provider of the run may see.</param>
/// <param name="Page">The number of a page which the material has.</param>
internal sealed record ReadMaterialRequest(AgentSessionKey SessionKey, AgentMaterial Material, int Page);