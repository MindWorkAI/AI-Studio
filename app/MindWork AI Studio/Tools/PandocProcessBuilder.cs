using System.Diagnostics;
using System.Text;

using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using SharedTools;

namespace AIStudio.Tools;

public sealed class PandocProcessBuilder
{
    // Pandoc is a program of its own, so it has to fit the machine, not the build of AI Studio:
    private static readonly RID CPU_ARCHITECTURE = RID.Current;
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(PandocProcessBuilder));
    private const string FLATPAK_PANDOC_PLUGIN_BIN_DIRECTORY = "/app/plugins/pandoc/bin";

    // Tracks whether the first log has been written to avoid log spam on repeated calls:
    private static bool HAS_LOGGED_ONCE;

    private string? providedOutputFile;
    private string? providedInputFormat;
    private string? providedOutputFormat;
    private string? providedLuaFilter;
    private bool useStandaloneMode;
    private bool readsStandardInput;

    private readonly List<string> additionalArguments = new();

    private PandocProcessBuilder()
    {
    }

    public static PandocProcessBuilder Create() => new();

    /// <summary>
    /// Lets Pandoc read its input from the standard input of the process, in UTF-8 without a byte order mark,
    /// which Pandoc expects; a mark would end up as a stray character at the start of the document.
    /// </summary>
    /// <remarks>
    /// A text which AI Studio holds anyway thus needs no temporary file, see TemporaryFiles.
    /// </remarks>
    public PandocProcessBuilder WithStandardInput()
    {
        this.readsStandardInput = true;
        return this;
    }

    public PandocProcessBuilder WithOutputFile(string outputFile)
    {
        this.providedOutputFile = outputFile;
        return this;
    }
    
    public PandocProcessBuilder WithInputFormat(string inputFormat)
    {
        this.providedInputFormat = inputFormat;
        return this;
    }
    
    public PandocProcessBuilder WithOutputFormat(string outputFormat)
    {
        this.providedOutputFormat = outputFormat;
        return this;
    }
    
    /// <summary>
    /// Lets Pandoc change the document with a Lua filter before it writes it.
    /// </summary>
    /// <remarks>
    /// Pandoc starts in the folder of the filter and gets only its name. On Windows, Pandoc opens a filter through the
    /// code page of the system, which lacks characters a folder may hold, such as those of a username.
    /// Every other path of the call has to be absolute, therefore.
    /// </remarks>
    /// <param name="filterFile">The absolute path of the filter. Its name holds only ASCII characters.</param>
    public PandocProcessBuilder WithLuaFilter(string filterFile)
    {
        this.providedLuaFilter = filterFile;
        return this;
    }

    public PandocProcessBuilder AddArgument(string argument)
    {
        this.additionalArguments.Add(argument);
        return this;
    }

    public PandocProcessBuilder UseStandaloneMode()
    {
        this.useStandaloneMode = true;
        return this;
    }
    
    public async Task<PandocPreparedProcess> BuildAsync(RustService rustService)
    {
        var pandocExecutable = await PandocExecutablePath(rustService);
        var startInfo = new ProcessStartInfo
        {
            FileName = pandocExecutable.Executable,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (this.readsStandardInput)
        {
            startInfo.RedirectStandardInput = true;
            startInfo.StandardInputEncoding = new UTF8Encoding(false);
        }

        // Use argument tokens instead of a single command string so paths with spaces
        // or Unicode characters are passed to Pandoc unchanged on all platforms.
        if (this.useStandaloneMode)
            startInfo.ArgumentList.Add("--standalone");

        if (!string.IsNullOrWhiteSpace(this.providedInputFormat))
        {
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add(this.providedInputFormat);
        }

        if (!string.IsNullOrWhiteSpace(this.providedOutputFormat))
        {
            startInfo.ArgumentList.Add("-t");
            startInfo.ArgumentList.Add(this.providedOutputFormat);
        }

        if (!string.IsNullOrWhiteSpace(this.providedLuaFilter))
        {
            startInfo.WorkingDirectory = Path.GetDirectoryName(this.providedLuaFilter);
            startInfo.ArgumentList.Add("--lua-filter");
            startInfo.ArgumentList.Add(Path.GetFileName(this.providedLuaFilter));
        }

        foreach (var additionalArgument in this.additionalArguments)
        {
            if (!string.IsNullOrWhiteSpace(additionalArgument))
                startInfo.ArgumentList.Add(additionalArgument);
        }

        if (!string.IsNullOrWhiteSpace(this.providedOutputFile))
        {
            startInfo.ArgumentList.Add("-o");
            startInfo.ArgumentList.Add(this.providedOutputFile);
        }

        return new(startInfo, pandocExecutable.IsLocalInstallation);
    }
    
    /// <summary>
    /// Returns the path to the pandoc executable.
    /// </summary>
    /// <remarks>
    /// Any local installation of pandoc will be preferred over the system-wide installation.
    /// When a local installation is found, its absolute path will be returned. In case no local
    /// installation is found, the name of the pandoc executable will be returned.
    /// </remarks>
    /// <param name="rustService">Global rust service to access file system and data dir.</param>
    /// <returns>Path to the pandoc executable.</returns>
    private static async Task<PandocExecutable> PandocExecutablePath(RustService rustService)
    {
        //
        // Determine if we should log (only on the first call):
        //
        var shouldLog = !HAS_LOGGED_ONCE;

        try
        {
            //
            // First, we try to find the pandoc executable in the data directory.
            // Any local installation should be preferred over the system-wide installation.
            //
            var localInstallationRootDirectory = await Pandoc.GetPandocDataFolder(rustService);

            //
            // Check if the data directory path is valid:
            //
            if (string.IsNullOrWhiteSpace(localInstallationRootDirectory))
            {
                if (shouldLog)
                    LOGGER.LogWarning("The local data directory path is empty or null. Cannot search for local Pandoc installation.");
            }
            else if (!Directory.Exists(localInstallationRootDirectory))
            {
                // The usual case until the user installs Pandoc through AI Studio, so no warning:
                if (shouldLog)
                    LOGGER.LogInformation("The local Pandoc installation directory does not exist: '{LocalInstallationRootDirectory}'.", localInstallationRootDirectory);
            }
            else
            {
                //
                // The directory exists, search for the pandoc executable:
                //
                var executableName = PandocExecutableName;
                if (shouldLog)
                    LOGGER.LogInformation("Searching for Pandoc executable '{ExecutableName}' in: '{LocalInstallationRootDirectory}'.", executableName, localInstallationRootDirectory);

                try
                {
                    //
                    // First, check the root directory itself:
                    //
                    var rootExecutablePath = Path.Combine(localInstallationRootDirectory, executableName);
                    if (File.Exists(rootExecutablePath))
                    {
                        if (shouldLog)
                            LOGGER.LogInformation("Found local Pandoc installation at the root path: '{Path}'.", rootExecutablePath);

                        HAS_LOGGED_ONCE = true;
                        return new(rootExecutablePath, true);
                    }

                    //
                    // Then, search all subdirectories:
                    //
                    var subdirectories = Directory.GetDirectories(localInstallationRootDirectory, "*", SearchOption.AllDirectories);
                    foreach (var subdirectory in subdirectories)
                    {
                        var pandocPath = Path.Combine(subdirectory, executableName);
                        if (File.Exists(pandocPath))
                        {
                            if (shouldLog)
                                LOGGER.LogInformation("Found local Pandoc installation at: '{Path}'.", pandocPath);

                            HAS_LOGGED_ONCE = true;
                            return new(pandocPath, true);
                        }
                    }

                    if (shouldLog)
                        LOGGER.LogWarning("No Pandoc executable found in local installation directory or its subdirectories.");
                }
                catch (Exception ex)
                {
                    //
                    // Always logged, in contrast to the lines above: those describe a stable setup,
                    // while this one is a transient fault, e.g. an unreachable data directory on a
                    // network drive. Suppressing repeats would hide it after the first call.
                    //
                    LOGGER.LogWarning(ex, "Error while searching for a local Pandoc installation in: '{LocalInstallationRootDirectory}'.", localInstallationRootDirectory);
                }
            }

            var runtimeInfo = await rustService.GetRuntimeInfo();
            foreach (var candidate in SystemPandocExecutableCandidates(PandocExecutableName, runtimeInfo.LinuxPackageType))
            {
                if (!File.Exists(candidate))
                    continue;

                if (shouldLog)
                    LOGGER.LogInformation("Found system Pandoc installation at: '{Path}'.", candidate);

                return new(candidate, false);
            }

            //
            // When no local installation was found, we assume that the pandoc executable is in the system PATH:
            //
            if (shouldLog)
                LOGGER.LogInformation("Falling back to system PATH for the Pandoc executable: '{ExecutableName}'.", PandocExecutableName);
            
            return new(PandocExecutableName, false);
        }
        finally
        {
            HAS_LOGGED_ONCE = true;
        }
    }
    
    /// <summary>
    /// Reads the os platform to determine the used executable name.
    /// </summary>
    public static string PandocExecutableName => CPU_ARCHITECTURE is RID.WIN_ARM64 or RID.WIN_X64 ? "pandoc.exe" : "pandoc";

    private static IEnumerable<string> SystemPandocExecutableCandidates(string executableName, LinuxPackageType linuxPackageType)
    {
        var candidates = new List<string>();

        switch (CPU_ARCHITECTURE)
        {
            case RID.WIN_X64 or RID.WIN_ARM64:
                AddCandidate(candidates, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pandoc", executableName);
                AddCandidate(candidates, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Pandoc", executableName);
                AddCandidate(candidates, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Pandoc", executableName);
                break;

            case RID.OSX_X64 or RID.OSX_ARM64:
                AddCandidate(candidates, "/opt/homebrew/bin", executableName);
                AddCandidate(candidates, "/usr/local/bin", executableName);
                AddCandidate(candidates, "/usr/bin", executableName);
                break;

            case RID.LINUX_X64 or RID.LINUX_ARM64:
                if (linuxPackageType is LinuxPackageType.FLATPAK)
                    AddCandidate(candidates, FLATPAK_PANDOC_PLUGIN_BIN_DIRECTORY, executableName);

                AddCandidate(candidates, "/usr/local/bin", executableName);
                AddCandidate(candidates, "/usr/bin", executableName);
                AddCandidate(candidates, "/snap/bin", executableName);

                var homeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                AddCandidate(candidates, homeDirectory, ".local", "bin", executableName);
                break;
        }

        foreach (var pathDirectory in GetPathDirectories())
            AddCandidate(candidates, pathDirectory, executableName);

        var comparer = CPU_ARCHITECTURE is RID.WIN_X64 or RID.WIN_ARM64
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        return candidates.Distinct(comparer);
    }

    private static IEnumerable<string> GetPathDirectories()
    {
        var pathValue = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathValue))
            yield break;

        foreach (var pathDirectory in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            yield return pathDirectory;
    }

    private static void AddCandidate(List<string> candidates, params string[] pathParts)
    {
        if (pathParts.Any(string.IsNullOrWhiteSpace))
            return;

        candidates.Add(Path.Combine(pathParts));
    }
}