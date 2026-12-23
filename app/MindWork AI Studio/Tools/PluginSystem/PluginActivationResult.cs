namespace AIStudio.Tools.PluginSystem;

/// <summary>
/// Which plugins an organization enabled through its approvals.
/// </summary>
/// <param name="Enforced">The plugins the user may not switch off.</param>
/// <param name="Defaults">The plugins which are enabled by default, and which the user may switch off.</param>
/// <param name="WereSettingsChanged">Whether the settings changed and have to be stored.</param>
/// <param name="AppliedActivations">The new list of the hashes whose default was applied, to assign as a whole when the settings changed.</param>
/// <param name="EnabledPlugins">The new list of the enabled plugins, with those a default enabled, to assign as a whole when the settings changed.</param>
internal sealed record PluginActivationResult(IReadOnlySet<Guid> Enforced, IReadOnlySet<Guid> Defaults, bool WereSettingsChanged, List<string> AppliedActivations, List<Guid> EnabledPlugins);