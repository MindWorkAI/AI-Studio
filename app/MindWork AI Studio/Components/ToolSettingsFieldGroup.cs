namespace AIStudio.Components;

/// <summary>
/// One group of the settings fields of a <see cref="ToolSettingsSection"/>.
/// </summary>
/// <param name="Key">The group's name from the schema, or empty for the ungrouped fields.</param>
/// <param name="Fields">The fields of this group, in the order the tools declared them.</param>
internal sealed record ToolSettingsFieldGroup(string Key, List<ToolSettingsSectionField> Fields);