namespace AIStudio.Tools.PluginSystem;

/// <summary>
/// Which plugins an organization enabled through its approvals.
/// </summary>
/// <param name="Enforced">The plugins the user may not switch off.</param>
/// <param name="Defaults">The plugins which are enabled by default, and which the user may switch off.</param>
/// <param name="WereSettingsChanged">Whether the settings changed and have to be stored.</param>
internal sealed record PluginActivationResult(IReadOnlySet<Guid> Enforced, IReadOnlySet<Guid> Defaults, bool WereSettingsChanged);