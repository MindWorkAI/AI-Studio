using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// What every tool which writes files does alike around the writing itself: it offers the folders, describes its calls, and lets the user choose another folder.
/// </summary>
internal static class FileWritingToolCalls
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileWritingToolCalls).Namespace, nameof(FileWritingToolCalls));

    /// <summary>
    /// The argument with the path of the file, which every tool names alike.
    /// </summary>
    public const string PATH_ARGUMENT = "path";

    /// <summary>
    /// The argument which says what to do when the file exists.
    /// </summary>
    public const string IF_EXISTS_ARGUMENT = "if_exists";

    /// <summary>
    /// The value of that argument, and its default, which leaves an existing file as it is.
    /// </summary>
    public const string REFUSE = "refuse";

    /// <summary>
    /// The value of that argument which replaces an existing file.
    /// </summary>
    public const string OVERWRITE = "overwrite";

    /// <summary>
    /// The value of that argument which adds to the end of an existing file.
    /// </summary>
    public const string APPEND = "append";

    /// <summary>
    /// What leaving that argument out does, completing "Leave it out ...".
    /// </summary>
    public const string WITHOUT_IF_EXISTS = "to leave an existing file as it is";

    /// <summary>
    /// The values of that argument for a tool which writes every file as a whole.
    /// </summary>
    public static readonly string[] WHOLE_FILE_VALUES = [REFUSE, OVERWRITE];

    /// <summary>
    /// The values of that argument for a tool which can also add to a file.
    /// </summary>
    public static readonly string[] GROWING_FILE_VALUES = [REFUSE, OVERWRITE, APPEND];

    /// <summary>
    /// Reads what a tool which can also add to a file does when the file exists.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <exception cref="ArgumentException">The argument is none of the offered values.</exception>
    public static FileWriteMode ReadGrowingFileMode(JsonElement arguments) => ToolArgumentReader.ReadOptionalChoice(arguments, IF_EXISTS_ARGUMENT, GROWING_FILE_VALUES, WITHOUT_IF_EXISTS) switch
    {
        OVERWRITE => FileWriteMode.OVERWRITE,
        APPEND => FileWriteMode.APPEND,
        _ => FileWriteMode.REFUSE,
    };

    /// <summary>
    /// Reads what a tool which writes every file as a whole does when the file exists.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <exception cref="ArgumentException">The argument is none of the offered values.</exception>
    public static FileWriteMode ReadWholeFileMode(JsonElement arguments) => ToolArgumentReader.ReadOptionalChoice(arguments, IF_EXISTS_ARGUMENT, WHOLE_FILE_VALUES, WITHOUT_IF_EXISTS) is OVERWRITE ? FileWriteMode.OVERWRITE : FileWriteMode.REFUSE;

    /// <summary>
    /// Finds out where the tools may write in a chat right now.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools.</param>
    /// <param name="chatThread">The chat.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    public static Task<FileWritingAccess> LoadAccessAsync(ToolSettingsService toolSettingsService, ChatThread chatThread, DefaultWriteFolder defaultWriteFolder) =>
        LoadAccessAsync(toolSettingsService, chatThread, defaultWriteFolder, new KnownFileContents(), []);

    /// <summary>
    /// Finds out where the tools may write right now, for a call which is about to be confirmed.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools.</param>
    /// <param name="context">What the call is described with.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    public static Task<FileWritingAccess> LoadAccessAsync(ToolSettingsService toolSettingsService, ToolCallDescriptionContext context, DefaultWriteFolder defaultWriteFolder) =>
        LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder, context.KnownFileContents, context.OfferedToolDefinitions);

    /// <summary>
    /// Finds out where the tools may write right now, for a call which runs.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools.</param>
    /// <param name="context">The call.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    public static Task<FileWritingAccess> LoadAccessAsync(ToolSettingsService toolSettingsService, ToolExecutionContext context, DefaultWriteFolder defaultWriteFolder) =>
        LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder, context.KnownFileContents, context.OfferedToolDefinitions);

    private static async Task<FileWritingAccess> LoadAccessAsync(ToolSettingsService toolSettingsService, ChatThread chatThread, DefaultWriteFolder defaultWriteFolder, KnownFileContents knownContents, IReadOnlyList<ToolDefinition> offeredToolDefinitions) =>
        new(await FileWritingSettings.LoadAsync(toolSettingsService), chatThread, FolderList.HomeFolder, defaultWriteFolder.FullPath, defaultWriteFolder.LinuxPackageType, knownContents: knownContents, isReadingOffered: offeredToolDefinitions.Any(definition => definition.Id is ToolSelectionRules.READ_FILE_TOOL_ID));

    /// <summary>
    /// Lists the folders the model may write into in the description of a function, by their labels.
    /// </summary>
    /// <param name="function">The function as registered.</param>
    /// <param name="roots">The folders.</param>
    /// <returns>The function to offer in this request, or null without a folder: the model should not learn about a tool which can only fail.</returns>
    public static ToolFunctionDefinition? DescribeFolders(ToolFunctionDefinition function, FileWriteRootSet roots)
    {
        if (roots.WritableRoots.Count == 0)
            return null;

        var description = new StringBuilder(function.DescriptionForLLM);
        description.AppendLineLF();
        description.AppendLineLF();
        description.AppendLineLF($"The folders you may write into, by the label which the {PATH_ARGUMENT} of a file begins with. Each includes its subfolders:");
        foreach (var root in roots.WritableRoots)
            description.AppendLineLF(DescribeFolder(root, isWriteFolder: root == roots.WriteFolder));

        return function with { DescriptionForLLM = description.ToString().TrimEnd() };
    }

    private static string DescribeFolder(FileSearchRoot root, bool isWriteFolder) => (root.Kind, isWriteFolder) switch
    {
        (FileSearchRootKind.CHAT, _) => $"- {root.Label} (chosen by the user for this chat)",
        (_, true) => $"- {root.Label} (for files which belong into none of the other folders)",
        (FileSearchRootKind.WRITE, false) => $"- {root.Label} (for the files of this task)",
        _ => $"- {root.Label}",
    };

    /// <summary>
    /// Says what a call is about to do with a file, for the user who confirms it.
    /// </summary>
    /// <remarks>
    /// Names the file and the folders by their full paths, which the model never sees.
    /// </remarks>
    /// <param name="plan">What the call will do.</param>
    /// <param name="bytes">How many bytes the call writes.</param>
    public static List<ToolCallSentence> Describe(FileWritePlan plan, long bytes)
    {
        var path = ToolCallValue.OfPath(plan.Target.FullPath);
        List<ToolCallSentence> sentences = plan.Action switch
        {
            FileWriteAction.CREATE => [new(TB("The AI wants to create the file '{0}' with a size of {1}."), [path, SizeOf(bytes)])],

            FileWriteAction.OVERWRITE =>
            [
                new(TB("The AI wants to overwrite the file '{0}'."), [path]),
                new(TB("The file takes {0} now and will take {1} afterwards."), [SizeOf(plan.PreviousBytes), SizeOf(bytes)]),
                ..DescribeKnowledge(plan),
                new(TB("Its previous content cannot be restored.")),
            ],

            _ when plan.IsByAIAlone => [new(TB("The AI wants to add {0} to the end of the file '{1}', which it wrote in this chat."), [SizeOf(bytes), path])],
            _ => [new(TB("The AI wants to add {0} to the end of the file '{1}', which exists already and takes {2}."), [SizeOf(bytes), path, SizeOf(plan.PreviousBytes)])],
        };

        return [..sentences, ..DescribePlace(plan.Target)];
    }

    /// <summary>
    /// Says what a call is about to do with a file whose size nobody knows yet, for the user who confirms it.
    /// </summary>
    /// <remarks>
    /// An Office document takes its size only once it came about, and it comes about only once the user agreed. So the
    /// confirmation names no size rather than one it guessed. Such a file is always written as a whole.
    /// </remarks>
    /// <param name="plan">What the call will do.</param>
    public static List<ToolCallSentence> DescribeWithoutSize(FileWritePlan plan)
    {
        var path = ToolCallValue.OfPath(plan.Target.FullPath);
        List<ToolCallSentence> sentences = plan.Action is FileWriteAction.CREATE
            ? [new(TB("The AI wants to create the file '{0}'."), [path])]
            :
            [
                new(TB("The AI wants to overwrite the file '{0}'."), [path]),
                new(TB("The file takes {0} now."), [SizeOf(plan.PreviousBytes)]),
                ..DescribeKnowledge(plan),
                new(TB("Its previous content cannot be restored.")),
            ];

        return [..sentences, ..DescribePlace(plan.Target)];
    }

    /// <summary>
    /// Says that the AI is about to replace more than it has read. A file it has not read at all never gets here, see
    /// FileWritingAccess.Plan.
    /// </summary>
    private static IEnumerable<ToolCallSentence> DescribeKnowledge(FileWritePlan plan)
    {
        if (KnownFileContents.KnowledgeOf(plan.KnownParts) is FileContentKnowledge.PART)
            yield return new(TB("The AI has read only a part of the file, so it does not know everything that gets lost."));
    }

    /// <summary>
    /// Says what the user should know about the place of a file, e.g., that its folder will be created.
    /// </summary>
    private static IEnumerable<ToolCallSentence> DescribePlace(FileWriteTarget target)
    {
        if (FindLinkedPath(target) is { } linkedPath)
            yield return new(TB("The path leads through a link, so the file really lies at '{0}'."), [ToolCallValue.OfPath(linkedPath)]);

        if (Path.GetDirectoryName(target.FullPath) is { } folder && !Directory.Exists(folder))
            yield return new(TB("The folder '{0}' does not exist yet, so it will be created."), [ToolCallValue.OfPath(folder)]);

        if (FileWritingAccess.IsLaunchable(target))
            yield return new(TB("The system does not show a file of this type but runs it, as soon as somebody opens it."));
    }

    /// <summary>
    /// What the model learns about a file which was written. It never contains what the file holds.
    /// </summary>
    public static JsonObject DescribeResult(FileWriteOutcome outcome) => new()
    {
        ["path"] = outcome.Plan.Target.DisplayPath,
        ["action"] = outcome.Plan.Action switch
        {
            FileWriteAction.CREATE => "created",
            FileWriteAction.OVERWRITE => "overwritten",
            _ => "appended",
        },
        ["bytes"] = outcome.File.SizeBytes,
    };

    /// <summary>
    /// Offers the user to write a file into another folder than the model chose, see ChangeFolder.
    /// </summary>
    /// <remarks>
    /// Work which sets its own folders offers no other ones. A call which names a folder it may not write into never gets
    /// here: the tool refuses it, and the model learns which folders it may choose from.
    /// </remarks>
    /// <param name="argumentsJson">The arguments of the call as they stand, which the tool could read.</param>
    /// <param name="path">The path in them.</param>
    /// <param name="mode">What the call does when the file exists.</param>
    /// <param name="access">Where the tools may write.</param>
    public static ToolCallAdjustment? OfferOtherFolder(string argumentsJson, string path, FileWriteMode mode, FileWritingAccess access)
    {
        if (access.ChatThread.RuntimeFileWriteScope is not null || !access.TryResolveTarget(path, out var target, out _) || target is null)
            return null;

        return new ToolCallAdjustment
        {
            Kind = ToolCallAdjustmentKind.FOLDER,
            Folders = Path.GetDirectoryName(target.FullPath) is { } folder && PathTools.FindNearestExistingPath(folder) is { } existingFolder ? [existingFolder] : [],
            ApplyAsync = chosenFolder => Task.FromResult(ChangeFolder(argumentsJson, path, mode, chosenFolder, access)),
        };
    }

    /// <summary>
    /// Lets a call write its file into the folder the user chose on the confirmation, under the name the model gave it.
    /// </summary>
    /// <remarks>
    /// A folder which may not be written into yet joins the folders of the chat, as in FindFilesTool.ChangeFolder, or is
    /// opened for writing when it is one of them already. So it shows in the tool selection, where the user can take both
    /// back. The new arguments name the folder by its label, as the model knows the folders. A folder in which the call
    /// would be refused changes nothing, neither the call nor the folders of the chat.
    /// </remarks>
    /// <param name="argumentsJson">The arguments of the call as they stand.</param>
    /// <param name="path">The path in them.</param>
    /// <param name="mode">What the call does when the file exists.</param>
    /// <param name="chosenFolder">The full path of the folder the user chose.</param>
    /// <param name="access">Where the tools may write. The folders of its chat change when the folder joins them.</param>
    /// <returns>The arguments with the new path, or why the file cannot be written into the folder.</returns>
    internal static ToolCallAdjustmentResult ChangeFolder(string argumentsJson, string path, FileWriteMode mode, string chosenFolder, FileWritingAccess access)
    {
        if (FileSearchRoots.NormalizeFolderPath(chosenFolder) is not { } folder || !Directory.Exists(folder))
            return ToolCallAdjustmentResult.Refused(ChatSearchFolderNotices.MissingFolder(chosenFolder));

        var root = access.Roots.FindWritableRoot(folder);
        var needsRight = root is null;
        if (needsRight)
        {
            if (FileSearchRoots.IsExcludedFolder(folder, access.HomeFolder, access.Settings.Files.Exclusions))
                return ToolCallAdjustmentResult.Refused(ChatSearchFolderNotices.ExcludedFolder(folder));

            List<ChatFolder> folders = [..access.ChatThread.Folders];
            ChatSearchFolders.Allow(folders, folder, ChatFolderAccess.READ_AND_WRITE);
            access = access.WithChatFolders(folders);
            root = access.Roots.FindWritableRoot(folder);
        }

        var fileName = path.Split(['/', '\\'])[^1];
        if (root is null || !access.TryResolveTarget(FileSearchRoots.DisplayPathOf(root, Path.Combine(folder, fileName)), out var target, out _) || target is null)
            return ToolCallAdjustmentResult.Refused(string.Format(TB("The AI cannot write this file into the folder '{0}'."), folder));

        if (mode is FileWriteMode.REFUSE && target.Exists)
            return ToolCallAdjustmentResult.Refused(string.Format(TB("The folder '{0}' already contains a file named '{1}', and the AI did not ask to overwrite it."), folder, fileName));

        // Before the folder joins the chat, since the call would be refused there:
        if (mode is FileWriteMode.OVERWRITE && !access.KnowsContentOf(target))
            return ToolCallAdjustmentResult.Refused(string.Format(TB("The folder '{0}' already contains a file named '{1}'. The AI has not read that file, so it cannot overwrite it."), folder, fileName));

        if (needsRight)
            ChatSearchFolders.Allow(access.ChatThread.Folders, folder, ChatFolderAccess.READ_AND_WRITE);

        var arguments = JsonNode.Parse(argumentsJson)?.AsObject() ?? [];
        arguments[PATH_ARGUMENT] = target.DisplayPath;
        return ToolCallAdjustmentResult.Adjusted(arguments.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS));
    }

    /// <summary>
    /// The place of a file whose path leads through a link inside of its folder; null for any other file.
    /// </summary>
    /// <remarks>
    /// The folder itself may well lie behind a link, e.g., below /var on a Mac. The user chose it, so that is no news.
    /// </remarks>
    private static string? FindLinkedPath(FileWriteTarget target)
    {
        var pathWithoutLinks = Path.Combine(PathTools.ResolveLinks(target.Root.FolderPath), Path.GetRelativePath(target.Root.FolderPath, target.FullPath));
        return string.Equals(pathWithoutLinks, target.PhysicalPath, PathTools.COMPARISON) ? null : target.PhysicalPath;
    }

    private static ToolCallValue SizeOf(long bytes) => ToolCallValue.Of(bytes.FileSize());
}