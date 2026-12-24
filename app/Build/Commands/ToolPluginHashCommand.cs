using System.Globalization;
using System.Text;

using SharedTools;

namespace Build.Commands;

public sealed class ToolPluginHashCommand
{
    /// <summary>
    /// Defines the command "tool-plugin-hash".
    /// </summary>
    public static Command CreateCommand()
    {
        var pluginDir = new Argument<string>("pluginDir") { Description = "Path to the tool plugin directory" };
        var luaSnippet = new Option<bool>("--lua-snippet") { Description = "Also print a Lua snippet for CONFIG[\"SETTINGS\"]" };
        var command = new Command("tool-plugin-hash", "Compute the canonical hash of a tool plugin over all files of its directory") { pluginDir, luaSnippet };
        command.SetAction((parseResult, _) => new ToolPluginHashCommand().ComputeToolPluginHash(parseResult.GetRequiredValue(pluginDir), parseResult.GetValue(luaSnippet)));
        return command;
    }

    public async Task ComputeToolPluginHash(string pluginDir, bool luaSnippet = false)
    {
        if (!Environment.IsWorkingDirectoryValid())
            return;

        var resolvedPath = Path.GetFullPath(pluginDir, Directory.GetCurrentDirectory());
        if (!Directory.Exists(resolvedPath))
        {
            Console.WriteLine($"- Error: The plugin directory '{resolvedPath}' does not exist.");
            return;
        }

        if (!File.Exists(Path.Join(resolvedPath, "plugin.lua")))
        {
            Console.WriteLine($"- Error: The directory '{resolvedPath}' contains no plugin.lua.");
            return;
        }

        //
        // The same limits as in AI Studio: a hash of a plugin which AI Studio refuses to load would
        // approve nothing.
        //
        string pluginHash;
        try
        {
            var files = ToolPluginHash.ListFiles(resolvedPath);
            var violations = ToolPluginFileLimits.Check(files);
            if (violations.Count > 0)
            {
                foreach (var violation in violations)
                    Console.WriteLine($"- Error: {violation.Describe()}");

                return;
            }

            pluginHash = (await ToolPluginHash.ComputeAsync(files)).Hash;
        }
        catch (Exception e) when (e is ToolPluginFileException or IOException or UnauthorizedAccessException or EncoderFallbackException or ArgumentException)
        {
            Console.WriteLine($"- Error: {e.Message}");
            return;
        }

        Console.WriteLine(pluginHash);

        if (!luaSnippet)
            return;

        var displayName = Path.GetFileName(resolvedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var approvedAtUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        Console.WriteLine();
        Console.WriteLine("""CONFIG["SETTINGS"]["DataToolPlugins.ApprovedToolPlugins"] = {""");
        Console.WriteLine("    {");
        Console.WriteLine($"""        ["PluginHash"] = "{pluginHash}",""");
        Console.WriteLine($"""        ["DisplayName"] = "{LuaTools.EscapeLuaString(displayName)}",""");
        Console.WriteLine("""        ["Comment"] = "<optional comment>",""");
        Console.WriteLine("""        ["ApprovedBy"] = "<optional approver>",""");
        Console.WriteLine($"""        ["ApprovedAtUtc"] = "{approvedAtUtc}",""");
        Console.WriteLine("    }");
        Console.WriteLine("}");
    }
}