namespace SharedTools;

/// <summary>
/// Tells that the files of a tool plugin cannot be hashed, and which file is the reason.
/// </summary>
/// <param name="problem">Why the files cannot be hashed.</param>
/// <param name="relativePath">The path of the file, relative to the plugin directory and with forward slashes.</param>
public sealed class ToolPluginFileException(ToolPluginFileProblem problem, string relativePath) : Exception(Describe(problem, relativePath))
{
    /// <summary>
    /// Why the files cannot be hashed.
    /// </summary>
    public ToolPluginFileProblem Problem { get; } = problem;

    /// <summary>
    /// The path of the file, relative to the plugin directory and with forward slashes.
    /// </summary>
    public string RelativePath { get; } = relativePath;

    private static string Describe(ToolPluginFileProblem problem, string relativePath) => problem switch
    {
        ToolPluginFileProblem.LINK => $"The plugin contains the link '{relativePath}'. A tool plugin contains no symbolic links and no junctions.",
        ToolPluginFileProblem.SAME_NAME => $"The plugin contains two files named '{relativePath}', in two different Unicode normalizations.",
        ToolPluginFileProblem.CHANGED_WHILE_READING => $"The file '{relativePath}' changed while it was read.",
        ToolPluginFileProblem.TOO_MANY_FILES => $"The plugin has more than {ToolPluginFileLimits.MAX_FILES} files; '{relativePath}' is one too many.",

        _ => $"The file '{relativePath}' cannot be hashed.",
    };
}