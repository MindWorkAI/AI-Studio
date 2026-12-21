using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Components;

/// <summary>
/// One tool of a <see cref="ToolSettingsSection"/>.
/// </summary>
/// <param name="Definition">The tool.</param>
/// <param name="Implementation">The implementation of the tool, which labels and checks its fields.</param>
internal sealed record ToolSettingsSectionTool(ToolDefinition Definition, IToolImplementation Implementation);