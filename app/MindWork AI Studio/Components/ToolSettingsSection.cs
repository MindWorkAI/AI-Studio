using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Components;

/// <summary>
/// The settings of the tools which share one settings owner in a <see cref="ToolSettingsForm"/>, shown and saved together.
/// </summary>
/// <param name="Tools">The tools, in the order of the collection.</param>
/// <param name="Values">The values as they are being edited, shared by all of these tools.</param>
/// <param name="LoadedValues">The values as they were loaded when the form opened, to tell which secrets the user changed.</param>
/// <param name="FieldGroups">The groups of their fields, in the order the tools declared them.</param>
internal sealed record ToolSettingsSection(IReadOnlyList<ToolSettingsSectionTool> Tools, Dictionary<string, string> Values, IReadOnlyDictionary<string, string> LoadedValues, IReadOnlyList<ToolSettingsFieldGroup> FieldGroups);