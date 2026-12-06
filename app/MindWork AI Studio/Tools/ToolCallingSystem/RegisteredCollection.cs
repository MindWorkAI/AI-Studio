namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A declared collection as registered, holding only the tools which are registered themselves.
/// </summary>
/// <param name="Definition">The definition, reduced to the registered tools.</param>
/// <param name="Collection">The collection, which presents the definition.</param>
internal sealed record RegisteredCollection(ToolCollectionDefinition Definition, IToolCollection Collection);