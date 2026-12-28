using AIStudio.AIOperations.PluginAudit;

namespace AIStudio.Settings;

/// <summary>
/// Reads and writes the result of the security audit of an assistant plugin.
/// </summary>
/// <remarks>
/// SAFE is the strictest level a plugin may have to reach, but as a result, it would let every plugin pass.
/// </remarks>
internal sealed class PluginAuditResultConverter() : SettingsEnumConverter<PluginAuditLevel>(PluginAuditLevel.UNKNOWN);