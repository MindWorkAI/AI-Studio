namespace AIStudio.Agents.Sessions;

/// <summary>
/// The materials of a session, as one of its runs may see them.
/// </summary>
/// <param name="Materials">The materials whose title and summary the run may know, in the order they were stored.</param>
/// <param name="StricterCount">How many others there are, which demand more than the run does so far. Even their titles may tell what is in them, so nothing but their number is known here.</param>
public sealed record AgentMaterialList(IReadOnlyList<AgentMaterial> Materials, int StricterCount);