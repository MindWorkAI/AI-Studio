using System.Text;

namespace SharedTools;

/// <summary>
/// Computes the canonical hash of a tool plugin over all of its files.
/// </summary>
/// <remarks>
/// A tool plugin is approved, or consented to, by this hash. Unlike the hash of an assistant plugin,
/// it takes every file of the plugin directory into account, not only the Lua files, so that no part
/// of a plugin changes without its hash; ToolPluginHashWriter describes the format. AI Studio and the
/// build command tool-plugin-hash both list the files here, which is why they agree.<br/><br/>
/// A tool plugin contains no symbolic links and no junctions: what is hashed has to be what lies in the
/// plugin directory. Other kinds of reparse points, such as files which a cloud storage keeps online
/// only, are no links and stay allowed. The plugin directory itself may be a link, e.g., to a folder in
/// which its author develops it.<br/><br/>
/// The paths are taken in Unicode normalization form C, since macOS may write the same name decomposed,
/// and a hash computed there has to match the one computed elsewhere. The files which file managers
/// leave in every folder they open, such as .DS_Store, are left out: opening a plugin in Finder must not
/// withdraw its approval. No such file is ever loaded as code.<br/><br/>
/// What lies in the plugin directory is trusted to be a regular file or a folder: .NET tells neither a
/// named pipe nor a device from a file, and reading a named pipe would wait for a writer. Only somebody
/// who can write into the plugins folder could place one there, and a plugin imported from a ZIP archive
/// never holds one.
/// </remarks>
public static class ToolPluginHash
{
    /// <summary>
    /// Lists the entries of one directory, hidden and system files included, without following anything.
    /// </summary>
    private static readonly EnumerationOptions ENTRIES_OF_ONE_DIRECTORY = new()
    {
        RecurseSubdirectories = false,
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// Lists all files of a tool plugin in the order the hash takes them.
    /// </summary>
    /// <param name="pluginDirectory">The plugin directory.</param>
    /// <returns>The files, sorted by the ordinal order of their relative paths.</returns>
    /// <remarks>Throws a ToolPluginFileException when the plugin contains a link, two names which differ only in their normalization, or more files than ToolPluginFileLimits.MAX_FILES.</remarks>
    public static IReadOnlyList<ToolPluginFile> ListFiles(string pluginDirectory)
    {
        var files = new List<ToolPluginFile>();
        AddFiles(new DirectoryInfo(pluginDirectory), string.Empty, files);
        files.Sort((first, second) => string.CompareOrdinal(first.RelativePath, second.RelativePath));

        for (var index = 1; index < files.Count; index++)
            if (string.Equals(files[index - 1].RelativePath, files[index].RelativePath, StringComparison.Ordinal))
                throw new ToolPluginFileException(ToolPluginFileProblem.SAME_NAME, files[index].RelativePath);

        return files;
    }

    /// <summary>
    /// Opens a listed file for reading.
    /// </summary>
    public static FileStream OpenFile(ToolPluginFile file) => new(file.FullPath, new FileStreamOptions
    {
        Mode = FileMode.Open,
        Access = FileAccess.Read,
        Share = FileShare.Read,
        Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
    });

    /// <summary>
    /// Computes the hash of a tool plugin.
    /// </summary>
    /// <param name="pluginDirectory">The plugin directory.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The hash over all files and the hash of each file.</returns>
    /// <remarks>Throws a ToolPluginFileException when the files cannot be hashed.</remarks>
    public static Task<ToolPluginHashResult> ComputeAsync(string pluginDirectory, CancellationToken cancellationToken = default) => ComputeAsync(ListFiles(pluginDirectory), cancellationToken);

    /// <summary>
    /// Computes the hash of a tool plugin over files which were listed before, e.g., to check their limits first.
    /// </summary>
    /// <param name="files">The files, as ListFiles listed them.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The hash over all files and the hash of each file.</returns>
    /// <remarks>Throws a ToolPluginFileException when a file changed since it was listed.</remarks>
    public static async Task<ToolPluginHashResult> ComputeAsync(IReadOnlyList<ToolPluginFile> files, CancellationToken cancellationToken = default)
    {
        using var writer = new ToolPluginHashWriter();
        foreach (var file in files)
        {
            await using var stream = OpenFile(file);
            await writer.AddAsync(file.RelativePath, stream, file.Length, cancellationToken);
        }

        return writer.Finish();
    }

    /// <summary>
    /// Brings a relative path into the form the hash takes: forward slashes, normalization form C.
    /// </summary>
    public static string NormalizePath(string relativePath) => relativePath.Replace('\\', '/').Normalize(NormalizationForm.FormC);

    private static void AddFiles(DirectoryInfo directory, string relativeDirectory, List<ToolPluginFile> files)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos("*", ENTRIES_OF_ONE_DIRECTORY))
        {
            var relativePath = NormalizePath($"{relativeDirectory}{entry.Name}");
            if (entry is FileInfo && IsLeftByAFileManager(entry.Name))
                continue;

            if (entry.LinkTarget is not null)
                throw new ToolPluginFileException(ToolPluginFileProblem.LINK, relativePath);

            switch (entry)
            {
                case DirectoryInfo subdirectory:
                    AddFiles(subdirectory, $"{relativePath}/", files);
                    break;

                case FileInfo file:
                    if (files.Count is ToolPluginFileLimits.MAX_FILES)
                        throw new ToolPluginFileException(ToolPluginFileProblem.TOO_MANY_FILES, relativePath);

                    files.Add(new ToolPluginFile(relativePath, file.FullName, file.Length));
                    break;
            }
        }
    }

    /// <summary>
    /// Whether a file is one a file manager leaves in the folders it opens.
    /// </summary>
    private static bool IsLeftByAFileManager(string fileName) =>
        fileName.Equals(".DS_Store", StringComparison.Ordinal)
        || fileName.StartsWith("._", StringComparison.Ordinal)
        || fileName.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
        || fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);
}