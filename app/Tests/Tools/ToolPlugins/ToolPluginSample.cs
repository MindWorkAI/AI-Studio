using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Loads a small valid tool plugin, of which a test changes only what it is about.
/// </summary>
/// <remarks>
/// The plugin has the collection glossary with the tool look_up. Loading it needs the capabilities of
/// the host in Program.SERVICE_PROVIDER as soon as it has permissions.
/// </remarks>
internal static class ToolPluginSample
{
    /// <summary>
    /// The ID of the plugin, unless a test names another one.
    /// </summary>
    public const string ID = "6f2d8b04-91c7-4e3a-b5d8-7a0c1e9f2b46";

    /// <summary>
    /// The namespace of the plugin, unless a test names another one.
    /// </summary>
    public const string NAMESPACE = "glossary";

    /// <summary>
    /// Loads the plugin.
    /// </summary>
    /// <param name="id">The ID of the plugin.</param>
    /// <param name="name">The name of the plugin.</param>
    /// <param name="pluginNamespace">The namespace of the plugin.</param>
    /// <param name="permissions">The entries of the table PERMISSIONS.</param>
    /// <param name="changes">Lua code which changes the tables of the plugin.</param>
    /// <returns>The plugin.</returns>
    public static async Task<PluginTools> LoadAsync(string id = ID, string name = "Glossary", string pluginNamespace = NAMESPACE, string permissions = "", string changes = "")
    {
        var permissionsTable = permissions.Length is 0 ? string.Empty : $"PERMISSIONS = {{ {permissions} }}";
        var code = $$"""
            ID = "{{id}}"
            NAME = "{{name}}"
            DESCRIPTION = "Looks up terms."
            VERSION = "1.0.0"
            TYPE = "TOOL"
            AUTHORS = {"MindWork AI"}
            SUPPORT_CONTACT = "MindWork AI"
            SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio"
            CATEGORIES = {"CORE"}
            TARGET_GROUPS = {"EVERYONE"}
            IS_MAINTAINED = true
            DEPRECATION_MESSAGE = ""
            NAMESPACE = "{{pluginNamespace}}"
            {{permissionsTable}}
            COLLECTIONS = {
                glossary = {
                    Name = "Glossary",
                    Description = "Explains terms.",
                    DescriptionForLLM = "Explains the terms of the organization.",
                    SystemPrompt = "Quote the glossary word for word.",
                    MinimumConfidence = "MEDIUM",
                    DataSecurity = "SELF_HOSTED",
                    Tools = { "look_up" },
                },
            }
            TOOLS = {
                look_up = {
                    Title = "Look up a term",
                    Description = "Finds a term in the glossary.",
                    DescriptionForLLM = "Finds a term in the glossary.",
                    Confirmation = { "The AI wants to look up '{term}'.", "It searches in the language '{language}'." },
                    Effect = "READ",
                    Parameters = {
                        type = "object",
                        required = { "term" },
                        properties = {
                            term = { type = "string", description = "The term to look up." },
                            language = { type = "string", description = "The language of the term.", enum = { "German", "English" } },
                            description = { type = "string", description = "What the term is about." },
                        },
                    },
                    Execute = function(args, ctx) return "Found" end,
                },
            }
            {{changes}}
            """;

        var plugin = await PluginFactory.Load(null, code);
        Assert.That(plugin, Is.TypeOf<PluginTools>(), string.Join(" ", plugin.Issues));
        Assert.That(plugin.IsValid, Is.True, string.Join(" ", plugin.Issues));
        return (PluginTools)plugin;
    }
}