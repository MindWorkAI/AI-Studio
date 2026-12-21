namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// The instructions of a tool collection for the system prompt, as each of its tools carries them.
/// </summary>
/// <remarks>
/// Only the registry hands these out, see ToolRegistry.RegisterCollection; whatever a tool source
/// wrote into a definition is dropped. The system prompt states them once, ahead of the instructions
/// of the tools, see ToolSelectionRules.BuildToolPolicyPrompt.<br/><br/>
/// The heading names the collection by its ID, as the sections of the tools name their function:
/// the display name of a collection is translated, and what the model reads stays the same in every
/// language.
/// </remarks>
/// <param name="CollectionId">The ID of the collection.</param>
/// <param name="Instructions">What the model has to know about the tools of the collection together.</param>
/// <param name="ToolIds">The IDs of the registered tools of the collection, in the order of the collection.</param>
public sealed record ToolCollectionPrompt(string CollectionId, string Instructions, IReadOnlyList<string> ToolIds);