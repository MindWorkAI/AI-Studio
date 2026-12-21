using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// A plugin which adds tools the AI may call.
/// </summary>
/// <remarks>
/// Organizations keep data which no tool of the app knows how to reach: a lookup table, an internal
/// directory, a database of their own. A tool plugin brings the tools for it, grouped into
/// collections, and runs each call in Lua.<br/><br/>
/// Tool plugins are a prototype behind the preview PRE_TOOL_PLUGINS_2026. For now, such a plugin
/// loads and starts with what every plugin has, but adds no tool yet.
/// </remarks>
public sealed class PluginTools(bool isInternal, LuaState state, PluginType type) : PluginBase(isInternal, state, type)
{
}