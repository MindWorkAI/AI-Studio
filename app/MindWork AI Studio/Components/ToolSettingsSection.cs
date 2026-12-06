using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Components;

/// <summary>
/// The settings of one tool in a <see cref="ToolSettingsForm"/>, as they are being edited.
/// </summary>
/// <param name="Definition">The tool.</param>
/// <param name="Implementation">The implementation of the tool, which labels and checks its fields.</param>
/// <param name="Values">The values as they are being edited.</param>
/// <param name="FieldGroups">The groups of its fields, in the order the tool declared them.</param>
internal sealed record ToolSettingsSection(ToolDefinition Definition, IToolImplementation Implementation, Dictionary<string, string> Values, IReadOnlyList<ToolSettingsFieldGroup> FieldGroups);