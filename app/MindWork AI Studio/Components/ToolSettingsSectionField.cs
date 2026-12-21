using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Components;

/// <summary>
/// One settings field of a <see cref="ToolSettingsSection"/>.
/// </summary>
/// <param name="Name">The name of the field, as the schema names it.</param>
/// <param name="Definition">The field, as the tool which presents it declared it.</param>
/// <param name="Tool">The first tool of the section which declares the field, which labels and checks it.</param>
internal sealed record ToolSettingsSectionField(string Name, ToolSettingsFieldDefinition Definition, ToolSettingsSectionTool Tool);