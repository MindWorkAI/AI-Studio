namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Says that each source of the content of a tool sets the provider confidence it needs, as each data source and
/// each mailbox does.
/// </summary>
/// <remarks>
/// The minimum of such a tool is only a floor below the levels of its sources. A low one reads as if any provider
/// saw the content, so the tool settings show the name instead, as long as nobody raised the minimum above its
/// default, see ToolCatalogItem.IsConfidenceSetPerSource.
/// </remarks>
/// <param name="Name">What the tool settings show instead of a level, e.g., "Per mailbox".</param>
/// <param name="Explanation">Where the sources set their levels, and what a level chosen for the tool still does.</param>
public sealed record PerSourceConfidence(string Name, string Explanation);