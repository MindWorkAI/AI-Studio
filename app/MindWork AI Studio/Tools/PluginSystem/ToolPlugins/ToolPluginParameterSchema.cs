using System.Text.Json;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The arguments a tool of a plugin takes, as a JSON schema the host wrote from the Lua table of the plugin.
/// </summary>
/// <param name="Schema">The JSON schema, with additionalProperties set to false on every object.</param>
/// <param name="IsStrict">Whether the tool may be offered in strict mode.</param>
/// <param name="PropertyNames">The names of the arguments at the top level, sorted.</param>
/// <param name="RequiredNames">The names of the arguments at the top level which the model has to pass, as the plugin lists them.</param>
public sealed record ToolPluginParameterSchema(JsonElement Schema, bool IsStrict, IReadOnlyList<string> PropertyNames, IReadOnlyList<string> RequiredNames);