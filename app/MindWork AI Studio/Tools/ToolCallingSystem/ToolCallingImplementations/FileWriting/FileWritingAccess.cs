using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Where the tools may write files in a chat, and what writing one would do.
/// </summary>
/// <remarks>
/// The one place which answers this for every tool that writes files. The tools ask anew for every call: the user may
/// change the folders of the chat or the settings meanwhile, or a folder may be gone.
/// </remarks>
/// <param name="settings">The settings of the tools.</param>
/// <param name="chatThread">The chat, for its folders, for the files the AI wrote in it, and for the limits of the work behind it.</param>
/// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
/// <param name="defaultWriteFolder">The write folder which counts while the settings name none, see DefaultWriteFolder; null when there is none.</param>
/// <param name="linuxPackageType">How AI Studio was packaged, for telling why it cannot write somewhere.</param>
/// <param name="chatFolders">The folders which count instead of those of the chat; null for those of the chat.</param>
/// <param name="isStandIn">Whether a folder lives in memory only; null asks the sandbox, see FlatpakSandbox.IsStandIn.</param>
/// <param name="knownContents">What the AI knows of the files in this answer; null when it knows none.</param>
/// <param name="isReadingOffered">Whether the AI can read files in this chat, for telling how it may get to know one.</param>
internal sealed class FileWritingAccess(FileWritingSettings settings, ChatThread chatThread, string? homeFolder, string? defaultWriteFolder, LinuxPackageType linuxPackageType, IReadOnlyList<ChatFolder>? chatFolders = null, Func<string, bool>? isStandIn = null, KnownFileContents? knownContents = null, bool isReadingOffered = true)
{
    private const int MAX_PATH_CHARACTERS = 2_000;
    private const int HIGHEST_FREE_NUMBER = 100;

    /// <summary>
    /// The folders, as they were when the call began.
    /// </summary>
    public FileWriteRootSet Roots { get; } = ResolveRoots(settings, chatFolders ?? chatThread.Folders, homeFolder, defaultWriteFolder, chatThread.RuntimeFileWriteScope);

    /// <summary>
    /// The settings of the tools.
    /// </summary>
    public FileWritingSettings Settings => settings;

    /// <summary>
    /// The chat the call was made in.
    /// </summary>
    public ChatThread ChatThread => chatThread;

    /// <summary>
    /// The home folder of the user, or null when there is none.
    /// </summary>
    public string? HomeFolder => homeFolder;

    /// <summary>
    /// How AI Studio was packaged.
    /// </summary>
    public LinuxPackageType LinuxPackageType => linuxPackageType;

    /// <summary>
    /// Whether the sandbox of a Flatpak would take a file into a folder and lose it as soon as AI Studio stops.
    /// </summary>
    /// <param name="folderPath">The full path of the folder, which need not exist yet.</param>
    public bool WouldLoseFilesIn(string folderPath) => linuxPackageType is LinuxPackageType.FLATPAK && (isStandIn ?? FlatpakSandbox.IsStandIn)(folderPath);

    /// <summary>
    /// Finds the folders the tools may write into.
    /// </summary>
    /// <param name="settings">The settings of the tools.</param>
    /// <param name="chatFolders">The folders the user chose for the chat.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none; null when there is none.</param>
    /// <param name="scope">The limits of the work behind the chat; null when it has none.</param>
    public static FileWriteRootSet ResolveRoots(FileWritingSettings settings, IReadOnlyList<ChatFolder> chatFolders, string? homeFolder, string? defaultWriteFolder, FileWriteScope? scope = null) =>
        FileWriteRoots.Resolve(homeFolder, FolderList.Resolve(settings.Files.FixedFolders, homeFolder), chatFolders, WriteFolder.Resolve(settings.WriteFolderEntry, defaultWriteFolder, homeFolder), settings.Files.Exclusions, scope);

    /// <summary>
    /// Reads a path which the model passed.
    /// </summary>
    /// <exception cref="ArgumentException">The path is missing, too long, or holds control characters.</exception>
    public static string ReadPath(JsonElement arguments, string propertyName) => ToolArgumentReader.ReadRequiredLine(arguments, propertyName, MAX_PATH_CHARACTERS);

    /// <summary>
    /// Finds the file which a path names.
    /// </summary>
    /// <param name="path">The path, as the model wrote it.</param>
    /// <returns>The file, which need not exist.</returns>
    /// <exception cref="ToolExecutionBlockedException">The path names no file which may be written.</exception>
    public FileWriteTarget ResolveTarget(string path)
    {
        if (this.Roots.WritableRoots.Count == 0)
            throw FileWritingRefusals.NoFolder();

        return this.TryResolveTarget(path, out var target, out var issue) && target is not null ? target : throw FileWritingRefusals.PathNotAllowed(path, issue, this.Roots);
    }

    /// <summary>
    /// Finds the file which a path names, or why it names none which may be written.
    /// </summary>
    public bool TryResolveTarget(string path, out FileWriteTarget? target, out FileWriteTargetIssue issue) => FileWriteRoots.TryResolveTarget(this.Roots, path, settings.Files.Exclusions, homeFolder, out target, out issue);

    /// <summary>
    /// Where the tools might write if the user had chosen other folders for the chat.
    /// </summary>
    /// <param name="folders">The folders, each with what the AI may do there.</param>
    public FileWritingAccess WithChatFolders(IReadOnlyList<ChatFolder> folders) => new(settings, chatThread, homeFolder, defaultWriteFolder, linuxPackageType, folders, isStandIn, knownContents, isReadingOffered);

    /// <summary>
    /// Finds out what writing a file would do right now.
    /// </summary>
    /// <remarks>
    /// A model writes a file anew from what it remembers, which is its own answer at best. So nobody replaces a file which
    /// the AI has not read as it is now, not even one it wrote itself in an earlier answer: the user may have changed it
    /// since. A file read only in part may be replaced, since a long one may never fit into the context window as a whole,
    /// but the confirmation says so, see FileWritingToolCalls.Describe. Adding to a file loses nothing.
    /// </remarks>
    /// <param name="target">The file.</param>
    /// <param name="mode">What to do when it exists.</param>
    /// <param name="bytes">How many bytes the call writes; null as long as nobody knows, e.g., before a Word document came about. The limit then counts only once the file is written.</param>
    /// <exception cref="ToolExecutionBlockedException">The file exists and has to stay as it is, the AI has not read it, or it would become too large.</exception>
    public FileWritePlan Plan(FileWriteTarget target, FileWriteMode mode, long? bytes)
    {
        var file = new FileInfo(target.PhysicalPath);
        if (!file.Exists)
        {
            this.CheckSize(target, bytes);
            return new(target, FileWriteAction.CREATE, 0, true, true, IsLaunchable(target) ? ToolApprovalRequirement.EVERY_CALL : ToolApprovalRequirement.ALWAYS);
        }

        var wasByAIAlone = chatThread.WroteAlone(target, file);
        var knownParts = this.FindKnownParts(file, mode);
        switch (mode)
        {
            case FileWriteMode.OVERWRITE:
                this.CheckSize(target, bytes);
                if (KnownFileContents.KnowledgeOf(knownParts) is FileContentKnowledge.NONE)
                    throw FileWritingRefusals.NotRead(target, isReadingOffered);

                return new(target, FileWriteAction.OVERWRITE, file.Length, wasByAIAlone, true, ToolApprovalRequirement.EVERY_CALL) { KnownParts = knownParts };

            case FileWriteMode.APPEND:
                this.CheckSize(target, file.Length + bytes);
                return new(target, FileWriteAction.APPEND, file.Length, wasByAIAlone, wasByAIAlone, wasByAIAlone && !IsLaunchable(target) ? ToolApprovalRequirement.ALWAYS : ToolApprovalRequirement.EVERY_CALL) { KnownParts = knownParts };

            default:
                throw FileWritingRefusals.Exists(target, FindFreePath(target));
        }
    }

    /// <summary>
    /// Whether the AI knows at least a part of a file as it is now, or there is nothing to know, see Plan.
    /// </summary>
    /// <param name="target">The file, which need not exist.</param>
    public bool KnowsContentOf(FileWriteTarget target)
    {
        var file = new FileInfo(target.PhysicalPath);
        return !file.Exists || KnownFileContents.KnowledgeOf(this.FindKnownParts(file, FileWriteMode.OVERWRITE)) is not FileContentKnowledge.NONE;
    }

    /// <summary>
    /// Finds the parts of a file which the AI knows as the file is now. An empty file has nothing to know.
    /// </summary>
    private IReadOnlyList<KnownFilePart> FindKnownParts(FileInfo file, FileWriteMode mode)
    {
        if (file.Length is 0)
            return [KnownFilePart.WHOLE_FILE];

        if (knownContents is null)
            return [];

        var state = new FileState(file.FullName, file.Length, file.LastWriteTimeUtc);
        return mode is FileWriteMode.APPEND ? knownContents.FindPartsAfterThisRound(state) : knownContents.FindParts(state);
    }

    private void CheckSize(FileWriteTarget target, long? bytes)
    {
        if (bytes is { } knownBytes && knownBytes > settings.MaxFileBytes)
            throw FileWritingRefusals.TooLarge(target, knownBytes, settings.MaxFileBytes);
    }

    // The system may run the file by the name in the path or by the one a link leads to:
    internal static bool IsLaunchable(FileWriteTarget target) => LaunchableFiles.IsLaunchable(target.FullPath) || LaunchableFiles.IsLaunchable(target.PhysicalPath);

    /// <summary>
    /// Finds a name next to a file which is free, e.g., "Report (2).md".
    /// </summary>
    /// <returns>The path as the model knows it; null when the first names are all taken.</returns>
    private static string? FindFreePath(FileWriteTarget target)
    {
        var folder = Path.GetDirectoryName(target.FullPath) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(target.FullPath);
        var extension = Path.GetExtension(target.FullPath);
        for (var number = 2; number <= HIGHEST_FREE_NUMBER; number++)
        {
            var freeName = $"{name} ({number}){extension}";
            if (PortableFileNames.FitsAtomicWrite(freeName) && !Path.Exists(Path.Combine(folder, freeName)))
                return FileSearchRoots.DisplayPathOf(target.Root, Path.Combine(folder, freeName));
        }

        return null;
    }
}