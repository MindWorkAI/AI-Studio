using System.Runtime.CompilerServices;

using Lua;

namespace AIStudio.Tests.Tools.PluginSystem;

/// <summary>
/// Reads the texts of the app and their translations from the source of the app.
/// </summary>
internal static class LanguageFiles
{
    /// <summary>
    /// The folder with the source of the app.
    /// </summary>
    public static readonly string APP_SOURCE_DIRECTORY = GetAppSourceDirectory();

    /// <summary>
    /// The folder with one folder for each language plugin.
    /// </summary>
    public static readonly string PLUGINS_DIRECTORY = Path.Combine(APP_SOURCE_DIRECTORY, "Plugins", "languages");

    /// <summary>
    /// Reads every text of the app in US English, as the I18N collector found it, by its keys.
    /// </summary>
    public static async Task<Dictionary<string, string>> ReadCollectedTextsAsync() => await ReadTextsAsync(Path.Combine(APP_SOURCE_DIRECTORY, "Assistants", "I18N", "allTexts.lua"));

    /// <summary>
    /// Reads the texts of a language plugin, by their keys.
    /// </summary>
    /// <param name="directory">The name of the folder of the plugin.</param>
    public static async Task<Dictionary<string, string>> ReadPluginTextsAsync(string directory) => await ReadTextsAsync(Path.Combine(PLUGINS_DIRECTORY, directory, "plugin.lua"));

    /// <summary>
    /// Reads the table UI_TEXT_CONTENT of a language file, by its keys.
    /// </summary>
    /// <remarks>
    /// The language plugins load their icon with require, which the tests need not.
    /// </remarks>
    private static async Task<Dictionary<string, string>> ReadTextsAsync(string path)
    {
        var state = LuaState.Create();
        await state.DoStringAsync($"function require(_) end\n{await File.ReadAllTextAsync(path)}");
        if (!state.Environment["UI_TEXT_CONTENT"].TryRead<LuaTable>(out var table))
            throw new InvalidOperationException($"The file '{path}' has no table UI_TEXT_CONTENT.");

        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var lastKey = LuaValue.Nil;
        while (table.TryGetNext(lastKey, out var pair))
        {
            if (pair.Value.TryRead<string>(out var value))
                texts[pair.Key.ToString()] = value;

            lastKey = pair.Key;
        }

        return texts;
    }

    private static string GetAppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "MindWork AI Studio"));
}