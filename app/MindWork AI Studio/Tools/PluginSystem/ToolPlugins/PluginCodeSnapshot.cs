using System.Text;

using SharedTools;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The Lua code of a tool plugin, read once and kept in memory, together with the hash over all of its files.
/// </summary>
/// <remarks>
/// A tool plugin runs from its snapshot only: when it loads, and, once its tools run, for every call.
/// What runs is therefore exactly what was hashed, and so exactly what an organization approved or a
/// user consented to, even when the files on the disk change meanwhile. A change on the disk leads to
/// a new snapshot with a new hash, once the plugins load again.<br/><br/>
/// The Lua files are kept as text. All other files are only read for the hash, since Lua reaches no
/// file but its modules. Limits keep the memory and the time small, see ToolPluginFileLimits.
/// </remarks>
public sealed class PluginCodeSnapshot
{
    /// <summary>
    /// The main file of every plugin, which AI Studio runs first.
    /// </summary>
    public const string MAIN_FILE = "plugin.lua";

    /// <summary>
    /// Reads UTF-8 and refuses invalid bytes instead of replacing them, since a replaced byte would run as other code than the file holds.
    /// </summary>
    private static readonly UTF8Encoding STRICT_UTF8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The snapshot of a plugin whose files could not be read: no code and no hash.
    /// </summary>
    public static readonly PluginCodeSnapshot NONE = new(string.Empty, new Dictionary<string, string>(), new Dictionary<string, string>());

    private readonly IReadOnlyDictionary<string, string> luaFiles;

    private PluginCodeSnapshot(string hash, IReadOnlyDictionary<string, string> fileHashes, IReadOnlyDictionary<string, string> luaFiles)
    {
        this.Hash = hash;
        this.FileHashes = fileHashes;
        this.luaFiles = luaFiles;
    }

    /// <summary>
    /// The hash over all files of the plugin, see ToolPluginHash.
    /// </summary>
    public string Hash { get; }

    /// <summary>
    /// The SHA-256 of each file, by its path relative to the plugin directory.
    /// </summary>
    public IReadOnlyDictionary<string, string> FileHashes { get; }

    /// <summary>
    /// The code of plugin.lua.
    /// </summary>
    public string MainCode => this.luaFiles.GetValueOrDefault(MAIN_FILE, string.Empty);

    /// <summary>
    /// Gets the code of a Lua file of the plugin.
    /// </summary>
    /// <param name="relativePath">The path relative to the plugin directory, with forward slashes, e.g., lib/helpers.lua.</param>
    /// <param name="code">The code of the file.</param>
    /// <returns>Whether the plugin has such a Lua file.</returns>
    public bool TryGetLuaFile(string relativePath, out string code)
    {
        if (this.luaFiles.TryGetValue(relativePath, out var found))
        {
            code = found;
            return true;
        }

        code = string.Empty;
        return false;
    }

    /// <summary>
    /// Makes a snapshot of Lua code which is in memory already, such as the code of a plugin without a directory.
    /// </summary>
    /// <param name="luaFiles">The code by the path of its file, relative to the plugin directory.</param>
    /// <param name="issues">Collects why the code cannot be hashed.</param>
    /// <returns>The snapshot, hashed over the code in UTF-8, or NONE when there was an issue.</returns>
    public static PluginCodeSnapshot FromLuaFiles(IReadOnlyDictionary<string, string> luaFiles, ICollection<string> issues)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (relativePath, code) in luaFiles)
            files[ToolPluginHash.NormalizePath(relativePath)] = code;

        using var writer = new ToolPluginHashWriter();
        foreach (var (relativePath, code) in files)
        {
            byte[] bytes;
            try
            {
                bytes = STRICT_UTF8.GetBytes(code);
            }
            catch (EncoderFallbackException)
            {
                // A string of .NET may hold half of a surrogate pair, which UTF-8 cannot express:
                return Refuse([ToolPluginIssues.NoUtf8(relativePath)], issues);
            }

            writer.Add(relativePath, bytes);
        }

        var result = writer.Finish();
        return new PluginCodeSnapshot(result.Hash, result.FileHashes, new Dictionary<string, string>(files, StringComparer.Ordinal));
    }

    /// <summary>
    /// Reads the snapshot of a plugin directory.
    /// </summary>
    /// <param name="pluginDirectory">The plugin directory.</param>
    /// <param name="issues">Collects why the files could not be read.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The snapshot, or NONE when there was an issue.</returns>
    public static async Task<PluginCodeSnapshot> ReadAsync(string pluginDirectory, ICollection<string> issues, CancellationToken cancellationToken = default)
    {
        var readIssues = new List<string>();
        try
        {
            var files = ToolPluginHash.ListFiles(pluginDirectory);
            readIssues.AddRange(ToolPluginFileLimits.Check(files).Select(Describe));
            if (readIssues.Count > 0)
                return Refuse(readIssues, issues);

            using var writer = new ToolPluginHashWriter();
            var luaFiles = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                await using var stream = ToolPluginHash.OpenFile(file);
                if (!file.IsLuaFile)
                {
                    await writer.AddAsync(file.RelativePath, stream, file.Length, cancellationToken);
                    continue;
                }

                // The same bytes go into the hash and, as text, into the snapshot:
                var bytes = await ReadLuaFileAsync(file, stream, cancellationToken);
                writer.Add(file.RelativePath, bytes);
                if (TryDecode(bytes, out var code))
                    luaFiles[file.RelativePath] = code;
                else
                    readIssues.Add(ToolPluginIssues.NoUtf8(file.RelativePath));
            }

            if (readIssues.Count > 0)
                return Refuse(readIssues, issues);

            var result = writer.Finish();
            return new PluginCodeSnapshot(result.Hash, result.FileHashes, luaFiles);
        }
        catch (ToolPluginFileException e)
        {
            readIssues.Add(e.Problem switch
            {
                ToolPluginFileProblem.LINK => ToolPluginIssues.Link(e.RelativePath),
                ToolPluginFileProblem.SAME_NAME => ToolPluginIssues.SameName(e.RelativePath),
                ToolPluginFileProblem.CHANGED_WHILE_READING => ToolPluginIssues.ChangedWhileReading(e.RelativePath),
                ToolPluginFileProblem.TOO_MANY_FILES => ToolPluginIssues.TooManyFiles(),

                _ => ToolPluginIssues.FilesNotReadable(e.Message),
            });
        }
        // Windows allows a file name with half of a surrogate pair, which neither the normalization nor UTF-8 can take:
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EncoderFallbackException or ArgumentException)
        {
            readIssues.Add(ToolPluginIssues.FilesNotReadable(e.Message));
        }

        return Refuse(readIssues, issues);
    }

    private static PluginCodeSnapshot Refuse(List<string> readIssues, ICollection<string> issues)
    {
        foreach (var issue in readIssues)
            issues.Add(issue);

        return NONE;
    }

    /// <summary>
    /// Describes a limit the files break, in the language of the user.
    /// </summary>
    private static string Describe(ToolPluginLimitViolation violation) => violation.Kind switch
    {
        ToolPluginLimitViolationKind.PLUGIN_TOO_LARGE => ToolPluginIssues.PluginTooLarge(violation.Size),
        ToolPluginLimitViolationKind.LUA_FILE_TOO_LARGE => ToolPluginIssues.LuaFileTooLarge(violation.RelativePath, violation.Size),
        ToolPluginLimitViolationKind.LUA_TOO_LARGE => ToolPluginIssues.LuaTooLarge(violation.Size),

        _ => violation.Describe(),
    };

    /// <summary>
    /// Reads a Lua file, which has to have exactly the length it had when it was listed.
    /// </summary>
    /// <remarks>
    /// The limits were checked against that length, so a file which grew since is never read beyond it.
    /// </remarks>
    private static async Task<byte[]> ReadLuaFileAsync(ToolPluginFile file, Stream stream, CancellationToken cancellationToken)
    {
        var bytes = new byte[(int)file.Length];
        var count = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken);
        if (count != bytes.Length || await stream.ReadAsync(new byte[1].AsMemory(), cancellationToken) > 0)
            throw new ToolPluginFileException(ToolPluginFileProblem.CHANGED_WHILE_READING, file.RelativePath);

        return bytes;
    }

    private static bool TryDecode(byte[] bytes, out string code)
    {
        //
        // AI Studio reads plugin.lua as text before it knows that the plugin is a tool plugin, and that
        // drops a byte order mark. The snapshot drops it as well, so that both read the same code:
        //
        var start = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        try
        {
            code = STRICT_UTF8.GetString(bytes, start, bytes.Length - start);
            return true;
        }
        catch (DecoderFallbackException)
        {
            code = string.Empty;
            return false;
        }
    }
}