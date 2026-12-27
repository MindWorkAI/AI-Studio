using System.Runtime.InteropServices;

using SharedTools;

namespace Build.Tools;

public static class Environment
{
    public const string DOTNET_VERSION = "net10.0";
    public const string BUILD_OFFLINE_ENVIRONMENT_VARIABLE = "AI_STUDIO_BUILD_OFFLINE";
    public static readonly Encoding UTF8_NO_BOM = new UTF8Encoding(false);
    
    private static readonly Dictionary<RID, string> ALL_RIDS = Enum.GetValues<RID>().Select(rid => new KeyValuePair<RID, string>(rid, rid.MicrosoftRid)).ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    
    public static bool IsWorkingDirectoryValid()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var mainFile = Path.Combine(currentDirectory, "Program.cs");
        var projectFile = Path.Combine(currentDirectory, "Build Script.csproj");
        
        if (!currentDirectory.EndsWith("Build", StringComparison.Ordinal) || !File.Exists(mainFile) || !File.Exists(projectFile))
        {
            Console.WriteLine("The current directory is not a valid working directory for the build script. Go to the /app/Build directory within the git repository.");
            return false;
        }
        
        return true;
    }

    public static string GetAIStudioDirectory()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var directory = Path.Combine(currentDirectory, "..", "MindWork AI Studio");
        return Path.GetFullPath(directory);
    }
    
    public static string GetTestsDirectory()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var directory = Path.Combine(currentDirectory, "..", "Tests");
        return Path.GetFullPath(directory);
    }

    public static string GetTrimSmokeTestDirectory()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var directory = Path.Combine(currentDirectory, "..", "TrimSmokeTest");
        return Path.GetFullPath(directory);
    }

    /// <summary>
    /// The root of the git repository, which is what a path in a report is written relative to.
    /// </summary>
    /// <remarks>
    /// GitHub resolves the file of an annotation against the checkout, not against wherever a tool
    /// happened to run. An absolute path of somebody's machine would therefore land the annotation
    /// nowhere, without saying so.
    /// </remarks>
    public static string GetRepositoryDirectory()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var directory = Path.Combine(currentDirectory, "..", "..");
        return Path.GetFullPath(directory);
    }

    public static string GetRustRuntimeDirectory()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var directory = Path.Combine(currentDirectory, "..", "..", "runtime");
        return Path.GetFullPath(directory);
    }
    
    public static string GetMetadataPath()
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var directory = Path.Combine(currentDirectory, "..", "..", "metadata.txt");
        return Path.GetFullPath(directory);
    }

    /// <summary>
    /// Replaces a leading ~ of a path, as shells do, with the home folder of the user.
    /// </summary>
    /// <remarks>
    /// A shell expands ~ only at the start of a word, so a path like --output=~/Downloads reaches the build script
    /// unexpanded, and NuShell passes a quoted ~ unexpanded as well.
    /// </remarks>
    /// <param name="path">The path as the user gave it.</param>
    /// <returns>The path with the home folder in place of a leading ~, or the path unchanged.</returns>
    public static string ExpandHomeDirectory(string path)
    {
        var homeDirectory = global::System.Environment.GetFolderPath(global::System.Environment.SpecialFolder.UserProfile);
        if (path == "~")
            return homeDirectory;

        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith(@"~\", StringComparison.Ordinal))
            return Path.Join(homeDirectory, path[2..]);

        return path;
    }

    public static bool IsOfflineBuildRequested(bool offlineOption)
    {
        if (offlineOption)
            return true;

        var environmentValue = global::System.Environment.GetEnvironmentVariable(BUILD_OFFLINE_ENVIRONMENT_VARIABLE);
        return environmentValue?.Trim().ToLowerInvariant() switch
        {
            "1" or "true" or "yes" or "on" => true,
            _ => false,
        };
    }

    public static string? GetOS()
    {
        if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return "windows";
        
        if(RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return "linux";
        
        if(RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return "darwin";

        Console.WriteLine($"Error: Unsupported OS '{RuntimeInformation.OSDescription}'");
        return null;
    }
    
    public static IEnumerable<RID> GetRidsForCurrentOS()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return ALL_RIDS.Where(rid => rid.Value.StartsWith("win-", StringComparison.Ordinal)).Select(n => n.Key);
        
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return ALL_RIDS.Where(rid => rid.Value.StartsWith("osx-", StringComparison.Ordinal)).Select(n => n.Key);
        
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return ALL_RIDS.Where(rid => rid.Value.StartsWith("linux-", StringComparison.Ordinal)).Select(n => n.Key);
        
        Console.WriteLine($"Error: Unsupported OS '{RuntimeInformation.OSDescription}'");
        return [];
    }
    
    public static RID GetCurrentRid()
    {
        var arch = RuntimeInformation.ProcessArchitecture;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return arch switch
            {
                Architecture.X64 => RID.WIN_X64,
                Architecture.Arm64 => RID.WIN_ARM64,
                
                _ => RID.NONE,
            };
        
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return arch switch
            {
                Architecture.X64 => RID.OSX_X64,
                Architecture.Arm64 => RID.OSX_ARM64,
                
                _ => RID.NONE,
            };
        
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return arch switch
            {
                Architecture.X64 => RID.LINUX_X64,
                Architecture.Arm64 => RID.LINUX_ARM64,
                
                _ => RID.NONE,
            };
        
        Console.WriteLine($"Error: Unsupported OS '{RuntimeInformation.OSDescription}'");
        return RID.NONE;
    }
}