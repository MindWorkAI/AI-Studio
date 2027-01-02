using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Searches the computer of the user for files by their names, never by what they hold.
/// </summary>
/// <remarks>
/// The model learns where files lie, how large they are, and when they were changed last, but it
/// never reads a file. It names the folders by their labels, so the full paths, which hold the name
/// of the user on most systems, stay with AI Studio, see FileSearchRoots.<br/><br/>
/// Searching the computer of the user is nothing anybody should allow by a setting alone, so every
/// search asks first, in every mode, see ApprovalRequirement. The folders are those of the Files tools,
/// see FilesRoots, and so are the settings, see FilesToolSettingsFields. Anybody who can put a file onto the computer names it, e.g., through a
/// download, so every path goes through the prompt injection filter as a name, see
/// PromptInjectionSourceKind.FILE_NAMES.
/// </remarks>
public sealed class FindFilesTool(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, PromptInjectionGuardService guardService, ILogger<FindFilesTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FindFilesTool).Namespace, nameof(FindFilesTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FindFilesTool).Namespace, nameof(FindFilesTool));

    private const string NAME_PATTERNS_ARGUMENT = "name_patterns";
    private const string FOLDER_ARGUMENT = "folder";
    private const string SUBFOLDER_ARGUMENT = "subfolder";
    private const string MODIFIED_AFTER_ARGUMENT = "modified_after";
    private const string MODIFIED_BEFORE_ARGUMENT = "modified_before";
    private const string ORDER_ARGUMENT = "order";
    private const string PAGE_ARGUMENT = "page";

    private const string ORDER_PATH = "path";
    private const string ORDER_NEWEST_FIRST = "newest_first";

    private static readonly string[] ORDER_VALUES = [ORDER_PATH, ORDER_NEWEST_FIRST];

    /// <summary>
    /// How long the list of name patterns may be.
    /// </summary>
    private const int MAX_NAME_PATTERNS_CHARACTERS = 500;

    /// <summary>
    /// How many name patterns one search may combine.
    /// </summary>
    private const int MAX_NAME_PATTERNS = 20;

    /// <summary>
    /// How long the path of a folder inside a searched folder may be.
    /// </summary>
    private const int MAX_SUBFOLDER_CHARACTERS = 500;

    /// <summary>
    /// What the tool does, before the folders it offers in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Find files on the computer of the user by their names, and optionally by when they were changed last. The tool never reads what a file holds. Returns the path of each file found, starting with the label of its folder, together with its size and the time of its last change.";

    /// <summary>
    /// Words the rules the model follows when it searches for files.
    /// </summary>
    /// <remarks>
    /// When finding files ends web search for the chat, the model learns so beforehand, so it searches
    /// the web first when a task needs both, instead of finding the web search gone, see WebSearchFirstRule.
    /// The registered instructions describe the default, which ends web search.
    /// </remarks>
    /// <param name="endsWebSearch">Whether finding files takes away a web search which the request offers.</param>
    internal static string BuildSystemPromptInstructions(bool endsWebSearch)
    {
        var webSearchRule = endsWebSearch ? WebSearchFirstRule.Build("Finding files makes", "search for files") : string.Empty;
        return $"""
                Use `find_files` to find files on the computer of the user by their names, e.g., when the user asks where a document lies, or which files of a kind changed lately. The tool never reads what a file holds; `read_file` does. The user sees each file found among the sources below your answer and can open it there.
                - Ask what the user looks for when it is unclear.
                - Write name patterns with the wildcards * and ?, e.g., `*invoice*.pdf;*Rechnung*.pdf`. They ignore case and match the name of a file, not its path. Think of the names the user likely chose, also in the language of the user, and combine several patterns in one search instead of searching several times.
                - To search only a part of a folder, pass its label in `folder` and the path inside it in `subfolder`.
                - The user chose the folders marked "chosen by the user for this chat" on purpose. When a request fits one of them, e.g., by its name or its topic, search that folder first instead of all folders, even when another folder contains it.
                - For the latest files, set `order` to `newest_first`, and narrow the search down with `modified_after` and `modified_before`.
                - When `has_more` is true, a further page holds more files. Refine the patterns or the folder before you turn pages.{webSearchRule}
                """;
    }

    public string ImplementationKey => ToolSelectionRules.FIND_FILES_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.FIND_FILES_TOOL_ID,
        ImplementationKey = ToolSelectionRules.FIND_FILES_TOOL_ID,

        //
        // The user chooses the folders of a search in the chat, and confirms every call there. An
        // assistant runs its calls where nobody can confirm them, see ToolRunConsentService. So do the
        // runs of the agent team, but the user chose their folders and allowed the tools beforehand:
        //
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT, Components.AGENT_MODE],
        },

        // The minimum provider confidence is that of the collection, see FilesToolCollection:
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FilesToolSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),

        // The default restriction ends no web search, see ResolveSystemPromptInstructionsAsync:
        SystemPromptInstructions = BuildSystemPromptInstructions(endsWebSearch: true),
        Function = new()
        {
            Name = ToolSelectionRules.FIND_FILES_TOOL_ID,
            DescriptionForLLM = DESCRIPTION,
            Parameters = BuildParameters(),
        },
    };

    /// <summary>
    /// Describes the folders this chat may search, and offers exactly those.
    /// </summary>
    /// <remarks>
    /// Without a folder to search, the tool stays out of the request, e.g., when the user wants only
    /// the folders of the chat searched and chose none yet: the model should not learn about a search
    /// which can only fail.
    /// </remarks>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var settingsValues = await toolSettingsService.GetSettingsAsync(definition);
        var roots = await FilesRoots.ResolveAsync(toolSettingsService, defaultWriteFolder, settingsValues, context);
        return roots.Roots.Count == 0 ? null : DescribeFolders(definition.Function, roots.Roots);
    }

    /// <inheritdoc />
    public async ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        // A chat which may no longer search the web has no web search among the candidates either:
        var settingsValues = await toolSettingsService.GetSettingsAsync(definition);
        return BuildSystemPromptInstructions(endsWebSearch: FilesToolSettings.ReadOutboundDataRestriction(settingsValues.GetValueOrDefault(FilesToolSettings.OUTBOUND_DATA_RESTRICTION_SETTING)) is not OutboundDataRestriction.UNRESTRICTED && WebSearchFirstRule.AppliesTo(context));
    }

    /// <summary>
    /// Lists the folders to search in the description of the function, by their labels.
    /// </summary>
    /// <param name="function">The function as registered.</param>
    /// <param name="roots">The folders to offer, in the order to list them.</param>
    /// <returns>The function to offer in this request.</returns>
    internal static ToolFunctionDefinition DescribeFolders(ToolFunctionDefinition function, IReadOnlyList<FileSearchRoot> roots)
    {
        var description = new StringBuilder(DESCRIPTION);
        description.AppendLineLF();
        description.AppendLineLF();
        description.AppendLineLF($"The folders you may search, by the label to pass in {FOLDER_ARGUMENT}. Each includes its subfolders:");

        //
        // The model learns which folders the user chose for this chat on purpose, so that it searches them first
        // when a request fits them, see BuildSystemPromptInstructions:
        //
        foreach (var root in roots)
            description.AppendLineLF(DescribeFolder(root));

        return function with
        {
            DescriptionForLLM = description.ToString().TrimEnd(),
            Parameters = BuildParameters(roots.Select(root => root.Label).ToArray()),
        };
    }

    /// <summary>
    /// One line of the list of folders: the label, and where the folder comes from when the model should know it.
    /// </summary>
    /// <remarks>
    /// A fixed folder of the settings other than the home folder gets no mark: it holds the files of the user as the
    /// home folder does, and the model does not need to know who chose it. The folder for new files gets one, so that the
    /// model looks there for what it wrote before.
    /// </remarks>
    /// <param name="root">The folder.</param>
    private static string DescribeFolder(FileSearchRoot root) => (root.IsHomeFolder, root.Kind) switch
    {
        (true, FileSearchRootKind.CHAT) => $"- {root.Label} (the home folder of the user, chosen by the user for this chat)",
        (true, _) => $"- {root.Label} (the home folder of the user)",
        (false, FileSearchRootKind.CHAT) => $"- {root.Label} (chosen by the user for this chat)",
        (false, FileSearchRootKind.WRITE) => $"- {root.Label} (holds the files you created)",
        _ => $"- {root.Label}",
    };

    /// <param name="folderLabels">The labels the model may pass, or none while no folders are known.</param>
    private static JsonElement BuildParameters(params string[] folderLabels) => ToolParameterSchemaBuilder.Create()
        .RequiredString(NAME_PATTERNS_ARGUMENT, $"File name patterns with the wildcards * and ?, separated by semicolons, e.g., *invoice*.pdf;*Rechnung*.pdf. They match the name of a file, not its path, and ignore case. At most {MAX_NAME_PATTERNS} patterns.")
        .OptionalEnum(FOLDER_ARGUMENT, "Optional label of the folder to search, out of those listed in the description of this tool. Leave it out to search all of them.", folderLabels)
        .OptionalString(SUBFOLDER_ARGUMENT, $"Optional path of a folder inside the folder named in {FOLDER_ARGUMENT}, relative to it and with / between the names, e.g., Documents/Invoices. Leave it out to search the whole folder. The search always includes the subfolders.")
        .OptionalString(MODIFIED_AFTER_ARGUMENT, "Optional: only files changed at this point in time or later, as a date such as 2026-09-01, or a date with a time of day such as 2026-09-01T14:30, in the time zone of the user.")
        .OptionalString(MODIFIED_BEFORE_ARGUMENT, $"Optional: only files changed before this point in time, written as for {MODIFIED_AFTER_ARGUMENT}.")
        .OptionalEnum(ORDER_ARGUMENT, $"Optional order of the files. {ORDER_PATH}, the default, lists them folder by folder; {ORDER_NEWEST_FIRST} lists the files changed last first, e.g., to find the latest invoice.", ORDER_VALUES)
        .OptionalInteger(PAGE_ARGUMENT, $"Optional page of results, starting at 1, at most {LocalFileSearch.MAX_PAGE}. Each page holds up to {LocalFileSearch.HITS_PER_PAGE} files.")
        .Build();

    public string Icon => AppIcons.FIND_FILES;

    // Anybody who can put a file onto the computer names it, e.g., through a download:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The search runs on this computer, and its arguments go nowhere else:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // A search of the computer of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows what the model searched for, which is what the user confirmed anyway:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Find Files");

    public string GetDescription() => TA("Lets the AI find files on your computer by their names, without reading them. You confirm every search.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDefaultValue(fieldName);

    public bool IsSettingsFieldVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => FilesToolSettingsFields.IsVisible(fieldName, settingsValues);

    /// <inheritdoc />
    /// <remarks>
    /// The warnings concern the settings of all Files tools, which the settings dialog shows once, so this tool reports
    /// them for the whole collection.
    /// </remarks>
    public IReadOnlyList<string> GetSettingsWarnings(IReadOnlyDictionary<string, string> settingsValues) => FilesToolSettingsFields.GetWarnings(settingsValues);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FilesToolSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    /// <remarks>
    /// Names the folders by their full paths: the user confirms the search, and the model never sees them.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var exclusions = FilesToolSettings.ReadExclusions(context.SettingsValues);
        var roots = AtLeastOneOf(await FilesRoots.ResolveAsync(toolSettingsService, defaultWriteFolder, context));
        var request = ReadRequest(arguments, roots.Roots, exclusions, context.TimeZone);
        return DescribeRequest(request, context.TimeZone);
    }

    /// <summary>
    /// Refuses a call which has nowhere to search.
    /// </summary>
    /// <remarks>
    /// The tool was offered with a folder to search. The user may have changed the folders of the chat or the settings
    /// meanwhile, or a folder may be gone.
    /// </remarks>
    /// <param name="roots">The folders of the call, found the same way as when the tool was offered.</param>
    /// <returns>The folders, at least one of which can be searched.</returns>
    /// <exception cref="ToolExecutionBlockedException">No folder can be searched.</exception>
    private static FileSearchRootSet AtLeastOneOf(FileSearchRootSet roots) => roots.Roots.Count > 0
        ? roots
        : throw new ToolExecutionBlockedException(TB("None of the folders chosen in this chat can be searched right now."));

    /// <inheritdoc />
    /// <remarks>
    /// The user may choose another folder for the search, see ChangeFolder. The folder selection opens where the
    /// search would begin.
    /// </remarks>
    public async ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var settings = FilesToolSettings.Read(context.SettingsValues);
        var homeFolder = FolderList.HomeFolder;
        var chatThread = context.ChatThread;
        var writing = await FilesRoots.LoadWritingAsync(toolSettingsService, defaultWriteFolder, context);
        var roots = FilesRoots.Resolve(settings, chatThread.Folders, homeFolder, writing, chatThread.RuntimeFileWriteScope);
        var request = ReadRequest(arguments, roots.Roots, settings.Exclusions, context.TimeZone);
        var argumentsJson = arguments.GetRawText();
        return new ToolCallAdjustment
        {
            Kind = ToolCallAdjustmentKind.FOLDER,
            Folders = [..request.Starts.Select(start => start.FolderPath)],
            ApplyAsync = folder => Task.FromResult(ChangeFolder(argumentsJson, folder, settings, chatThread, homeFolder, writing)),
        };
    }

    /// <summary>
    /// Lets a search look in the folder the user chose on its confirmation, instead of where the model wanted it to.
    /// </summary>
    /// <remarks>
    /// The folder is checked as in the tool selection, see ChatSearchFolders, and joins the folders of the chat
    /// unless the search covers it already as a folder of the settings, such as the home folder. So it shows in the tool
    /// selection, where the user can remove it again, and the search finds it when it runs. The new arguments name
    /// the folder by its label, as the model knows the folders; they drop the subfolder, which belonged to the
    /// folder the model chose, and the page, since the results of another folder start on page one.
    /// </remarks>
    /// <param name="argumentsJson">The arguments of the search as they stand, which the tool could read.</param>
    /// <param name="folder">The full path of the folder the user chose.</param>
    /// <param name="settings">The settings of the Files tools.</param>
    /// <param name="chatThread">The chat the search belongs to. Its folders change when the folder joins them.</param>
    /// <param name="homeFolder">The home folder of the user, or null when there is none.</param>
    /// <param name="writing">Where the tools of the same request write files; null when it offers none of them.</param>
    /// <returns>The arguments of the search in the chosen folder, or why the folder cannot be searched.</returns>
    internal static ToolCallAdjustmentResult ChangeFolder(string argumentsJson, string folder, FilesToolSettings settings, ChatThread chatThread, string? homeFolder, FileWritingAccess? writing = null)
    {
        if (FileSearchRoots.NormalizeFolderPath(folder) is not { } fullPath)
            return ToolCallAdjustmentResult.Refused(ChatSearchFolderNotices.MissingFolder(folder));

        var roots = FilesRoots.Resolve(settings, chatThread.Folders, homeFolder, writing, chatThread.RuntimeFileWriteScope);
        var root = FindRoot(roots, fullPath);
        if (root is null)
        {
            var additions = ChatSearchFolders.Add(chatThread.Folders, [fullPath], ChatFolderAccess.READ, homeFolder, settings.Exclusions);
            roots = FilesRoots.Resolve(settings, additions.Folders, homeFolder, writing, chatThread.RuntimeFileWriteScope);
            root = FindRoot(roots, fullPath);

            // Refused right away, or chosen before and out of reach right now:
            if (root is null)
                return ToolCallAdjustmentResult.Refused(additions.Excluded.Count > 0 || roots.ExcludedFolders.Contains(fullPath, PathTools.COMPARER)
                    ? ChatSearchFolderNotices.ExcludedFolder(fullPath)
                    : ChatSearchFolderNotices.MissingFolder(folder));

            // The user let the AI search there, not write:
            ChatSearchFolders.Allow(chatThread.Folders, fullPath, ChatFolderAccess.READ);
        }

        var arguments = JsonNode.Parse(argumentsJson)?.AsObject() ?? [];
        arguments[FOLDER_ARGUMENT] = root.Label;
        arguments.Remove(SUBFOLDER_ARGUMENT);
        arguments.Remove(PAGE_ARGUMENT);
        return ToolCallAdjustmentResult.Adjusted(arguments.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS));

        static FileSearchRoot? FindRoot(FileSearchRootSet rootSet, string path) => rootSet.Roots.FirstOrDefault(candidate => string.Equals(candidate.FolderPath, path, PathTools.COMPARISON));
    }

    /// <summary>
    /// Says what a search is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The search, as ReadRequest read it.</param>
    /// <param name="timeZone">The time zone of the user, in which the points in time are shown.</param>
    internal static ToolCallDescription DescribeRequest(FileSearchRequest request, TimeZoneInfo timeZone)
    {
        var patterns = ToolCallValue.List(request.NamePatterns);
        List<ToolCallSentence> sentences =
        [
            request.Starts is [var start]
                ? new(TB("The AI wants to search the folder '{0}' for files named {1}."), [ToolCallValue.OfPath(start.FolderPath), patterns])
                : new(TB("The AI wants to search the folders {0} for files named {1}."), [ToolCallValue.ListOfPaths([..request.Starts.Select(folder => folder.FolderPath)]), patterns])
        ];

        if (request.ModifiedFromUtc is { } modifiedFromUtc)
            sentences.Add(new(TB("Only files changed on {0} or later count."), [PointInTime(modifiedFromUtc, timeZone)]));

        if (request.ModifiedUntilUtc is { } modifiedUntilUtc)
            sentences.Add(new(TB("Only files changed before {0} count."), [PointInTime(modifiedUntilUtc, timeZone)]));

        if (request.Order is FileSearchOrder.NEWEST_FIRST)
            sentences.Add(new(TB("The files changed last come first.")));

        if (request.Page > 1)
            sentences.Add(new(TB("The AI asks for page {0} of the results."), [ToolCallValue.Of(request.Page)]));

        return new(sentences);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var timeZone = TimeZoneInfo.Local;
        var exclusions = FilesToolSettings.ReadExclusions(context.SettingsValues);
        var roots = AtLeastOneOf(await FilesRoots.ResolveAsync(toolSettingsService, defaultWriteFolder, context));
        var request = ReadRequest(arguments, roots.Roots, exclusions, timeZone);
        var searchResult = await LocalFileSearch.SearchAsync(request, token);

        var dataSourceSecurity = context.SettingsManager.ConfigurationData.DataSourceSecurity;
        var (hitsForProvider, leftOutForProviderCount, dataSources) = SelectHitsForProvider(searchResult.Hits, LocalFileRequirements.Create(context.SettingsManager.ConfigurationData.DataSources, dataSourceSecurity.MinimumOutboundDataRestriction), context.ProviderConfidence);
        var result = searchResult with { Hits = hitsForProvider };

        IReadOnlyList<string> paths;
        await using (var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope))
            paths = await guardService.SanitizeAsync(result.Hits.Select(hit => new PromptInjectionText(hit.DisplayPath, PromptInjectionSource.FileNames(hit.Root.Label))).ToList(), reportingScope);

        logger.LogInformation("File search finished. ToolCallId={ToolCallId}, FolderCount={FolderCount}, Order={Order}, Page={Page}, FileCount={FileCount}, LeftOutForProviderCount={LeftOutForProviderCount}, HasMore={HasMore}, InaccessibleFolderCount={InaccessibleFolderCount}, TimeBudgetExpired={TimeBudgetExpired}", context.ToolCallId, request.Starts.Count, request.Order, request.Page, result.Hits.Count, leftOutForProviderCount, result.HasMore, result.InaccessibleFolderCount, result.TimeBudgetExpired);

        // Finding nothing is no error; the model reads it from the empty list:
        var minimumConfidence = GetRequiredProviderConfidence(paths.Count, context.MinimumProviderConfidence);
        return new ToolExecutionResult
        {
            JsonContent = DescribeResult(request, result, paths, roots, timeZone, leftOutForProviderCount),
            Sources = BuildSources(result.Hits, paths),
            RequiredProviderConfidence = dataSources.Confidence > minimumConfidence ? dataSources.Confidence : minimumConfidence,

            // Of two equally strict levels, the data source is named, since it restricts the chat whatever the settings of the tools say:
            RequiredOutboundDataRestriction = dataSources.OutboundData.StricterOf(GetOutboundDataRequirement(paths.Count, FilesToolSettings.ReadOutboundDataRestriction(context.SettingsValues.GetValueOrDefault(FilesToolSettings.OUTBOUND_DATA_RESTRICTION_SETTING)))),
        };
    }

    /// <summary>
    /// Leaves out the files which lie in local data sources the provider may not see, and finds what the others demand.
    /// </summary>
    /// <remarks>
    /// A file in a local data source is as sensitive as that data source says, see LocalFileRequirements: a provider
    /// below its level must not even read its name, and a chat which read it demands the level from then on, as after
    /// a search of the data source. A file in no data source demands nothing here; the minimum of the collection
    /// applies to all of them, see GetRequiredProviderConfidence.
    /// </remarks>
    /// <param name="hits">The files of the page.</param>
    /// <param name="localFiles">The local data sources of the user.</param>
    /// <param name="providerConfidence">The confidence of the provider which reads the result.</param>
    internal static FileSearchHitsForProvider SelectHitsForProvider(IReadOnlyList<FileSearchHit> hits, LocalFileRequirements localFiles, ConfidenceLevel providerConfidence)
    {
        var selectedHits = new List<FileSearchHit>(hits.Count);
        var confidence = ConfidenceLevel.NONE;
        var outboundData = OutboundDataRequirement.NONE;
        foreach (var hit in hits)
        {
            var requirements = localFiles.Of(hit.FullPath);
            if (!providerConfidence.AllowsDataSourceConfidenceLevel(requirements.Confidence))
                continue;

            selectedHits.Add(hit);
            if (requirements.Confidence > confidence)
                confidence = requirements.Confidence;

            outboundData = outboundData.StricterOf(requirements.OutboundData);
        }

        return new FileSearchHitsForProvider(selectedHits, hits.Count - selectedHits.Count, new DataSourceRequirements(confidence, DataSourceSecurity.NOT_SPECIFIED, outboundData));
    }

    /// <summary>
    /// The provider confidence a chat needs from now on, once the model read the names of the files found.
    /// </summary>
    /// <remarks>
    /// A folder has no level of its own, as a data source or a mailbox has, so the names are as sensitive as the
    /// minimum of the collection says, unless they lie in a local data source, see SelectHitsForProvider. Without
    /// this, a chat which found files with a trusted provider would send their names to a less trusted one after a
    /// switch. A search which found nothing demands nothing.
    /// </remarks>
    /// <param name="fileCount">How many files the model reads in the result.</param>
    /// <param name="minimumProviderConfidence">The minimum of the tool as the user or the organization chose it, see ToolExecutionContext.MinimumProviderConfidence.</param>
    internal static ConfidenceLevel GetRequiredProviderConfidence(int fileCount, ConfidenceLevel minimumProviderConfidence) => fileCount > 0
        ? minimumProviderConfidence
        : ConfidenceLevel.NONE;

    /// <summary>
    /// The files found, as sources of the answer, so that the user can open them, copy their paths, or find them in
    /// the file manager.
    /// </summary>
    /// <remarks>
    /// Each source is titled with the path the model read, filtered as the model got it, so a name the filter
    /// redacted keeps its marker. Its address holds the full path, which never reaches the model: the note in front
    /// of an earlier answer names web addresses only, see ToolCallHistoryNote.
    /// </remarks>
    /// <param name="hits">The files found.</param>
    /// <param name="filteredPaths">Their paths as the model reads them, in the same order.</param>
    internal static IReadOnlyList<Source> BuildSources(IReadOnlyList<FileSearchHit> hits, IReadOnlyList<string> filteredPaths) =>
        hits.Select((hit, index) => new Source(filteredPaths[index], SourceExtensions.CreateFileSourceUrl(hit.FullPath), SourceOrigin.TOOL)).ToList();

    /// <summary>
    /// What a search demands of its chat.
    /// </summary>
    /// <remarks>
    /// Only the names of files found reach the model, so a search which found nothing demands nothing. The folders
    /// the model may search, which it reads in the description of the tool, are the ones the user chose to search.
    /// </remarks>
    /// <param name="fileCount">How many files the model reads in the result.</param>
    /// <param name="restriction">The level the settings of the tools demand, see FilesToolSettings.ReadOutboundDataRestriction.</param>
    internal static OutboundDataRequirement GetOutboundDataRequirement(int fileCount, OutboundDataRestriction restriction) => fileCount > 0 && restriction is not OutboundDataRestriction.UNRESTRICTED
        ? new(restriction, OutboundDataOrigin.LOCAL_FILES, string.Empty)
        : OutboundDataRequirement.NONE;

    /// <summary>
    /// Reads the search the model asked for.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the model may search, in the order they are offered.</param>
    /// <param name="exclusions">The parsed exclusion list.</param>
    /// <param name="timeZone">The time zone of the user, in which dates without an offset are read.</param>
    /// <returns>The search to run.</returns>
    /// <exception cref="ArgumentException">An argument is wrong, with a message for the model to correct it by.</exception>
    internal static FileSearchRequest ReadRequest(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions, TimeZoneInfo timeZone)
    {
        var namePatterns = ReadNamePatterns(arguments);
        var label = ToolArgumentReader.ReadOptionalChoice(arguments, FOLDER_ARGUMENT, roots.Select(root => root.Label).ToList(), "to search all listed folders");
        var subfolder = ToolArgumentReader.ReadOptionalLine(arguments, SUBFOLDER_ARGUMENT, MAX_SUBFOLDER_CHARACTERS, "to search the whole folder");
        var starts = ReadStarts(roots, label, subfolder, exclusions);

        var after = ToolArgumentReader.ReadOptionalDateTime(arguments, MODIFIED_AFTER_ARGUMENT, timeZone, "for files changed at any time");
        var before = ToolArgumentReader.ReadOptionalDateTime(arguments, MODIFIED_BEFORE_ARGUMENT, timeZone, "for files changed at any time up to now");
        if (after is { } since && before is { } until && since >= until)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{MODIFIED_AFTER_ARGUMENT}' must lie before argument '{MODIFIED_BEFORE_ARGUMENT}', but no file can be changed at {since:yyyy-MM-dd'T'HH:mmzzz} or later and before {until:yyyy-MM-dd'T'HH:mmzzz}. Swap the two, or leave one of them out."));

        var order = ToolArgumentReader.ReadOptionalChoice(arguments, ORDER_ARGUMENT, ORDER_VALUES, "to list the files folder by folder") switch
        {
            null or ORDER_PATH => FileSearchOrder.PATH,
            ORDER_NEWEST_FIRST => FileSearchOrder.NEWEST_FIRST,
            var other => throw new UnreachableException($"The order '{other}' was offered, but has no meaning."),
        };

        var page = ToolArgumentReader.ReadOptionalPositiveInt(arguments, PAGE_ARGUMENT, "to get the first page") ?? 1;
        if (page > LocalFileSearch.MAX_PAGE)
            throw new ArgumentException($"Argument '{PAGE_ARGUMENT}' must be at most {LocalFileSearch.MAX_PAGE}, but was {page}. Narrow the search down with more specific name patterns, a subfolder, or the dates instead.");

        return new(starts, namePatterns, exclusions, after?.UtcDateTime, before?.UtcDateTime, order, page);
    }

    /// <summary>
    /// Reads the file name patterns, and refuses everything that is not the name of a file.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The parsed patterns.</returns>
    /// <exception cref="ArgumentException">The patterns are wrong, with a message for the model to correct them by.</exception>
    private static string[] ReadNamePatterns(JsonElement arguments)
    {
        var text = ToolArgumentReader.ReadRequiredString(arguments, NAME_PATTERNS_ARGUMENT);
        if (text.Length > MAX_NAME_PATTERNS_CHARACTERS)
            throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' must be at most {MAX_NAME_PATTERNS_CHARACTERS} characters long, but had {text.Length}.");

        if (text.Any(char.IsControl))
            throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' must not contain control characters such as line breaks. Separate the patterns with semicolons.");

        var patterns = FileNamePatterns.Parse(text);
        if (patterns.Length == 0)
            throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' must hold at least one pattern, such as *.pdf.");

        if (patterns.Length > MAX_NAME_PATTERNS)
            throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' must hold at most {MAX_NAME_PATTERNS} patterns, but held {patterns.Length}.");

        foreach (var pattern in patterns)
        {
            //
            // The other folder-based features of the app accept selectors such as :text:, which judge
            // a file by its content. The file search never reads a file:
            //
            if (pattern.StartsWith(':') || pattern.EndsWith(':'))
                throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' holds '{pattern}', which is no file name pattern. The tool matches the names of files only, with the wildcards * and ?, such as *.pdf, and never reads what a file holds.");

            if (pattern.Contains("**", StringComparison.Ordinal))
                throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' holds '{pattern}', but a pattern takes single asterisks only, such as *invoice*.pdf. The search always includes the subfolders.");

            if (pattern is "." or ".." || pattern.IndexOfAny(['/', '\\']) >= 0)
                throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' holds '{pattern}', but a pattern matches the name of a file, not a path. Name the folder in '{FOLDER_ARGUMENT}' and '{SUBFOLDER_ARGUMENT}' instead.");

            // In the other folder-based features, a leading dot selects hidden files, e.g., .env:
            if (pattern.StartsWith('.'))
                throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' holds '{pattern}', but hidden files, whose names begin with a dot, are never found.");

            if (pattern.IndexOfAny(FileNamePatterns.INVALID_PATTERN_CHARACTERS) >= 0)
                throw new ArgumentException($"Argument '{NAME_PATTERNS_ARGUMENT}' holds '{pattern}', which contains a character no file name can hold.");
        }

        return patterns;
    }

    /// <summary>
    /// Finds where the search begins: in every folder asked for, or in a folder inside one of them.
    /// </summary>
    /// <param name="roots">The folders the model may search.</param>
    /// <param name="label">The label of the folder the model asked for, or null for all of them.</param>
    /// <param name="subfolder">The path of a folder inside it, or null for the whole folder.</param>
    /// <param name="exclusions">The parsed exclusion list.</param>
    /// <returns>Where the search begins, in the order of the folders.</returns>
    /// <exception cref="ArgumentException">The folder inside cannot be searched, with a message for the model to correct it by.</exception>
    private static List<FileSearchStart> ReadStarts(IReadOnlyList<FileSearchRoot> roots, string? label, string? subfolder, IReadOnlyList<string> exclusions)
    {
        var chosenRoots = label is null ? roots : roots.Where(root => string.Equals(root.Label, label, StringComparison.Ordinal)).ToList();
        if (subfolder is null)
            return chosenRoots.Select(root => new FileSearchStart(root, root.FolderPath)).ToList();

        // A path inside a folder means something for one folder only:
        if (chosenRoots.Count != 1)
            throw new ArgumentException($"Argument '{SUBFOLDER_ARGUMENT}' needs argument '{FOLDER_ARGUMENT}' to name the folder it lies in, since {chosenRoots.Count} folders are listed.");

        var root = chosenRoots[0];
        if (FileSearchRoots.TryResolveStart(root, subfolder, exclusions, out var start, out var issue) && start is not null)
            return [start];

        throw new ArgumentException(issue switch
        {
            FileSearchStartIssue.INVALID_PATH => $"Argument '{SUBFOLDER_ARGUMENT}' must be a path inside the folder '{root.Label}', relative to it and with / between the names, such as Documents/Invoices, but was '{subfolder}'. It must neither begin with / or ~ nor contain '..'.",
            FileSearchStartIssue.NOT_FOUND => $"The folder '{subfolder}' does not exist in the folder '{root.Label}'. Leave out '{SUBFOLDER_ARGUMENT}' to search the whole folder, which includes all of its subfolders.",
            FileSearchStartIssue.LEFT_OUT => $"The folder '{subfolder}' in the folder '{root.Label}' is hidden or excluded in the settings of the tool, so it is never searched.",
            _ => throw new UnreachableException($"The start issue '{issue}' has no meaning here."),
        });
    }

    /// <summary>
    /// Puts together what the model receives of a page of the search.
    /// </summary>
    /// <param name="request">The search which ran.</param>
    /// <param name="result">What it found.</param>
    /// <param name="paths">The paths of the files, filtered for prompt injections, in the order of the hits.</param>
    /// <param name="roots">The folders, for the folders of the chat which could not be searched.</param>
    /// <param name="timeZone">The time zone of the user, in which the times are written.</param>
    /// <param name="leftOutForProviderCount">How many files of the page lie in data sources the provider may not see, see SelectHitsForProvider.</param>
    internal static JsonObject DescribeResult(FileSearchRequest request, FileSearchResult result, IReadOnlyList<string> paths, FileSearchRootSet roots, TimeZoneInfo timeZone, int leftOutForProviderCount)
    {
        var files = new JsonArray();
        for (var index = 0; index < result.Hits.Count; index++)
        {
            var hit = result.Hits[index];
            files.Add(new JsonObject
            {
                ["path"] = paths[index],
                ["size_bytes"] = hit.SizeBytes,
                ["modified"] = TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(hit.LastModifiedUtc, DateTimeKind.Utc)), timeZone).ToString("yyyy-MM-dd'T'HH:mmzzz", CultureInfo.InvariantCulture),
            });
        }

        var description = new JsonObject
        {
            ["files"] = files,
            ["page"] = result.Page,
            ["has_more"] = result.HasMore,
        };

        var issues = new JsonArray();
        if (leftOutForProviderCount > 0)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"{leftOutForProviderCount} file(s) of this page lie in data sources of the user which the current AI model may not see, so they were left out."));

        if (result.InaccessibleFolderCount > 0)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"{result.InaccessibleFolderCount} folder(s) could not be read, e.g., for lack of permission, so files in them may be missing."));

        if (result.TimeBudgetExpired)
        {
            var newestFirstNote = request.Order is FileSearchOrder.NEWEST_FIRST ? ", and the newest files found need not be the newest of all" : string.Empty;
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"The search ran out of time after {LocalFileSearch.TIME_BUDGET.TotalSeconds:0} seconds, before it went through every folder, so files may be missing{newestFirstNote}. Narrow it down with a subfolder, more specific name patterns, or the dates."));
        }

        if (roots.MissingFolders.Count > 0)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"{roots.MissingFolders.Count} of the folders the user chose for this chat do not exist on this computer right now, so they were not searched."));

        if (roots.ExcludedFolders.Count > 0)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"{roots.ExcludedFolders.Count} of the folders the user chose for this chat are excluded in the settings of the tool, so they were not searched."));

        if (issues.Count > 0)
            description["issues"] = issues;

        return description;
    }

    /// <summary>
    /// A point in time in the time zone of the user, written the way the language in use writes it:
    /// the date alone when it is the beginning of a day, as when the model named only a date.
    /// </summary>
    private static ToolCallValue PointInTime(DateTime utc, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);
        return ToolCallValue.Of(local.TimeOfDay == TimeSpan.Zero ? local.ToString("d", I18N.I.Culture) : local.ToString("g", I18N.I.Culture));
    }
}