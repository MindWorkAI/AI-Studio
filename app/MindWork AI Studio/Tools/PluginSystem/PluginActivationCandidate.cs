namespace AIStudio.Tools.PluginSystem;

/// <summary>
/// A running plugin which an organization may have enabled through an approval.
/// </summary>
/// <param name="Id">The ID of the plugin.</param>
/// <param name="Name">The name of the plugin, for the log.</param>
/// <param name="PluginHash">The hash of the plugin, which an approval names.</param>
/// <param name="IsDeployed">Whether the organization deployed this copy of the plugin.</param>
internal sealed record PluginActivationCandidate(Guid Id, string Name, string PluginHash, bool IsDeployed);