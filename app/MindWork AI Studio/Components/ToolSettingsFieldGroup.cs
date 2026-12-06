using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Components;

/// <summary>
/// One group of the settings fields of a tool in a <see cref="ToolSettingsForm"/>.
/// </summary>
/// <param name="Key">The group's name from the schema, or empty for the ungrouped fields.</param>
/// <param name="Fields">The fields of this group, in the order the tool declared them.</param>
internal sealed record ToolSettingsFieldGroup(string Key, List<KeyValuePair<string, ToolSettingsFieldDefinition>> Fields);