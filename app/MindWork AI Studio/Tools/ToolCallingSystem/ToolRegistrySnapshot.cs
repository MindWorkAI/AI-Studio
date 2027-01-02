using System.Collections.Frozen;

using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// One state of the tool registry: the tools and collections of all sources, as one build registered them.
/// </summary>
/// <remarks>
/// Never changes once built. A rebuild replaces it as a whole, so whoever holds it sees one state
/// from beginning to end, even while the registry is being rebuilt. Every public method of
/// ToolRegistry therefore reads it exactly once and passes it on instead of asking the registry
/// again: a second read could meet another state, e.g., one in which the tools of a plugin are
/// gone.<br/><br/>
/// It answers only what follows from the registered tools and collections. Whatever depends on
/// the settings as well, such as whether a tool is switched off, stays with the registry.
/// </remarks>
/// <param name="definitionsById">The registered definitions, by the ID of their tool.</param>
/// <param name="implementationsByKey">The registered implementations, by their implementation key.</param>
/// <param name="collectionsById">The declared collections, by their ID.</param>
/// <param name="collectionIdsByToolId">The ID of the declared collection of each tool which belongs to one.</param>
internal sealed class ToolRegistrySnapshot(FrozenDictionary<string, ToolDefinition> definitionsById, FrozenDictionary<string, IToolImplementation> implementationsByKey, FrozenDictionary<string, RegisteredCollection> collectionsById, FrozenDictionary<string, string> collectionIdsByToolId)
{
    /// <summary>
    /// The state before the first build, which knows no tool.
    /// </summary>
    public static readonly ToolRegistrySnapshot EMPTY = new(FrozenDictionary<string, ToolDefinition>.Empty, FrozenDictionary<string, IToolImplementation>.Empty, FrozenDictionary<string, RegisteredCollection>.Empty, FrozenDictionary<string, string>.Empty);

    /// <summary>
    /// How many characters each tool adds to a request, with its function and its instructions.
    /// </summary>
    /// <remarks>
    /// Measured once per build, since the registered definitions never change. What a tool adds in a request, such as the
    /// names of the folders it reaches, does not count: whether the model has to search its tools is decided before the
    /// tools are asked.
    /// </remarks>
    private readonly FrozenDictionary<string, int> charactersByToolId = definitionsById.ToFrozenDictionary(entry => entry.Key, entry => entry.Value.Function.ToCountableText().Length + entry.Value.SystemPromptInstructions.Length, StringComparer.Ordinal);

    /// <summary>
    /// How many characters the instructions of each declared collection add to a request with at least one of its tools.
    /// </summary>
    private readonly FrozenDictionary<string, int> charactersByCollectionId = collectionsById.ToFrozenDictionary(entry => entry.Key, entry => entry.Value.Definition.SystemPromptInstructions.Length, StringComparer.Ordinal);

    public FrozenDictionary<string, ToolDefinition> DefinitionsById => definitionsById;

    public FrozenDictionary<string, IToolImplementation> ImplementationsByKey => implementationsByKey;

    public FrozenDictionary<string, RegisteredCollection> CollectionsById => collectionsById;

    /// <summary>
    /// The IDs of the tools which only a harness offers, see ToolActivation.HARNESS.
    /// </summary>
    public FrozenSet<string> HarnessToolIds { get; } = definitionsById.Values.Where(definition => definition.Activation is ToolActivation.HARNESS).Select(definition => definition.Id).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// The definition of a tool, or null when this state does not know the tool.
    /// </summary>
    public ToolDefinition? GetDefinition(string toolId) => this.DefinitionsById.GetValueOrDefault(toolId);

    /// <summary>
    /// The implementation which runs a tool, or null when none is registered for it.
    /// </summary>
    public IToolImplementation? GetImplementation(ToolDefinition definition) => this.ImplementationsByKey.GetValueOrDefault(definition.ImplementationKey);

    /// <summary>
    /// Whether the implementation of a tool says it does not exist right now, e.g., while its preview is switched off.
    /// </summary>
    /// <remarks>
    /// A definition without an implementation is not unavailable in this sense: the lists keep it
    /// as before, and every check leaves it out as a tool nobody knows.
    /// </remarks>
    public bool IsUnavailable(ToolDefinition definition) => this.GetImplementation(definition) is { IsAvailable: false };

    /// <summary>
    /// The ID of the collection a tool belongs to: its declared collection, or its own ID.
    /// </summary>
    public string GetCollectionId(string toolOrCollectionId) => collectionIdsByToolId.GetValueOrDefault(toolOrCollectionId, toolOrCollectionId);

    /// <summary>
    /// The IDs of the tools of a collection: those of a declared one, or the ID of the tool which forms it.
    /// </summary>
    public IReadOnlyList<string> GetToolIdsOfCollection(string collectionId) => this.CollectionsById.TryGetValue(collectionId, out var collection)
        ? collection.Definition.ToolIds
        : [collectionId];

    /// <summary>
    /// Estimates the tokens some tools take in a request which brings all of them along.
    /// </summary>
    /// <param name="toolIds">The IDs of the tools.</param>
    /// <returns>The estimate, with the instructions of each collection counted once.</returns>
    public int EstimateTokens(IReadOnlyCollection<string> toolIds) => ToolSearchRules.EstimateTokens(
        toolIds.Sum(toolId => this.charactersByToolId.GetValueOrDefault(toolId)) +
        toolIds.Select(this.GetCollectionId).Distinct(StringComparer.Ordinal).Sum(collectionId => this.charactersByCollectionId.GetValueOrDefault(collectionId)));

    /// <summary>
    /// The IDs which stand for a collection in the settings: its own first, then those of its tools.
    /// </summary>
    /// <remarks>
    /// The ID of a tool stands for its collection, so an entry made for the tool before it joined
    /// the collection, or by an administrator who named the tool, still counts.
    /// </remarks>
    public IReadOnlyList<string> GetSettingsIds(string collectionId) => [collectionId, ..this.GetToolIdsOfCollection(collectionId).Where(toolId => toolId != collectionId)];

    /// <summary>
    /// The minimum a collection asks for itself: the one it declares, or that of the tool which forms it.
    /// </summary>
    public ConfidenceLevel GetDefaultMinimumProviderConfidence(string collectionId)
    {
        if (this.CollectionsById.TryGetValue(collectionId, out var collection))
            return collection.Definition.MinimumProviderConfidence;

        return this.DefinitionsById.GetValueOrDefault(collectionId)?.MinimumProviderConfidence ?? ConfidenceLevel.NONE;
    }

    /// <summary>
    /// Whether this state knows a tool or a tool collection by this ID.
    /// </summary>
    public bool IsKnown(string toolOrCollectionId) => this.DefinitionsById.ContainsKey(toolOrCollectionId) || this.CollectionsById.ContainsKey(toolOrCollectionId);
}