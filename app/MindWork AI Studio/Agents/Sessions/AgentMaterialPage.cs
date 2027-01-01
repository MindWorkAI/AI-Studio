using AIStudio.Tools.RAG;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// One page of the text of a material.
/// </summary>
/// <param name="Number">The number of the page, from 1.</param>
/// <param name="Text">The text of the page.</param>
/// <param name="HasMore">Whether another page follows.</param>
/// <param name="Passages">The passages of the sources which are on the page, and those whose place nobody knows.</param>
public sealed record AgentMaterialPage(int Number, string Text, bool HasMore, IReadOnlyList<SourcePassage> Passages);