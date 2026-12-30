using System.Diagnostics;
using System.Text;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// What the Files tools which read a file share: the file a path names, the levels which reading it demands, and why an
/// image or a recording could not be read.
/// </summary>
/// <remarks>
/// Each tool reads a file in its own way, a part of it, its outline, or a search through it, but all of them name it by
/// the same path, check the same data sources, and restrict the chat alike. Keeping that in one place keeps one tool from
/// demanding less than another for the same file.
/// </remarks>
internal static class FilesToolReading
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FilesToolReading).Namespace, nameof(FilesToolReading));

    /// <summary>
    /// The name of the argument which names the file.
    /// </summary>
    public const string PATH_ARGUMENT = "path";

    /// <summary>
    /// How the model writes the path of a file.
    /// </summary>
    public const string PATH_DESCRIPTION = "The path of the file: the label of its folder, a slash, and the path inside the folder, with / between the names, as find_files writes it, e.g., ~/Documents/Offer.pdf.";

    /// <summary>
    /// How long the path of a file may be, label included.
    /// </summary>
    private const int MAX_PATH_CHARACTERS = 2_000;

    /// <summary>
    /// Describes the folders whose files the tool reaches in this request.
    /// </summary>
    /// <remarks>
    /// Without a folder, the tool stays out of the request, as Find Files does: the model should not learn about a tool
    /// which can only fail.
    /// </remarks>
    /// <param name="toolSettingsService">Reads the settings of the Files tools.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="context">The request.</param>
    /// <returns>The function to offer, or null to leave the tool out.</returns>
    public static async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ToolDefinition definition, ToolResolutionContext context)
    {
        var settingsValues = await toolSettingsService.GetSettingsAsync(definition);
        var roots = await FilesRoots.ResolveAsync(toolSettingsService, defaultWriteFolder, settingsValues, context);
        return roots.Roots.Count == 0 ? null : DescribeFolders(definition.Function, roots.Roots);
    }

    /// <summary>
    /// Lists the folders whose files the model may read in the description of a function, by their labels.
    /// </summary>
    /// <param name="function">The function as registered.</param>
    /// <param name="roots">The folders the tools reach, in the order to list them.</param>
    /// <returns>The function to offer in this request.</returns>
    public static ToolFunctionDefinition DescribeFolders(ToolFunctionDefinition function, IReadOnlyList<FileSearchRoot> roots)
    {
        var description = new StringBuilder(function.DescriptionForLLM);
        description.AppendLineLF();
        description.AppendLineLF();
        description.AppendLineLF($"The folders whose files you may read, by the label which the {PATH_ARGUMENT} of a file begins with. Each includes its subfolders:");
        foreach (var root in roots)
            description.AppendLineLF(root.IsHomeFolder ? $"- {root.Label} (the home folder of the user)" : $"- {root.Label}");

        return function with { DescriptionForLLM = description.ToString().TrimEnd() };
    }

    /// <summary>
    /// Whether a result of the tools in this request takes away a web search which the request offers, so that the model
    /// learns beforehand to search the web first, see WebSearchFirstRule.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the Files tools.</param>
    /// <param name="definition">The definition of the tool.</param>
    /// <param name="context">The request.</param>
    public static async ValueTask<bool> EndsWebSearchAsync(ToolSettingsService toolSettingsService, ToolDefinition definition, ToolResolutionContext context)
    {
        var settingsValues = await toolSettingsService.GetSettingsAsync(definition);
        return FilesToolSettings.ReadOutboundDataRestriction(settingsValues.GetValueOrDefault(FilesToolSettings.OUTBOUND_DATA_RESTRICTION_SETTING)) is not OutboundDataRestriction.UNRESTRICTED && WebSearchFirstRule.AppliesTo(context);
    }

    /// <summary>
    /// Finds the folders the tools reach in this call, the same way as when the tools were offered.
    /// </summary>
    /// <remarks>
    /// The user may have changed the folders of the chat or the settings since the tools were offered, or a folder may be
    /// gone.
    /// </remarks>
    /// <param name="toolSettingsService">Reads the settings of the tools which write files.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="context">The call.</param>
    /// <returns>The folders, at least one.</returns>
    /// <exception cref="ToolExecutionBlockedException">No folder can be reached.</exception>
    public static async Task<IReadOnlyList<FileSearchRoot>> RootsOfAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ToolExecutionContext context) => AtLeastOneOf(await FilesRoots.ResolveAsync(toolSettingsService, defaultWriteFolder, context));

    /// <summary>
    /// Finds the folders for the confirmation of a call, and refuses the call as its run would.
    /// </summary>
    /// <param name="toolSettingsService">Reads the settings of the tools which write files.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    /// <param name="context">What the call would run with.</param>
    /// <returns>The folders, at least one.</returns>
    /// <exception cref="ToolExecutionBlockedException">No folder can be reached.</exception>
    public static async Task<IReadOnlyList<FileSearchRoot>> RootsOfAsync(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, ToolCallDescriptionContext context) => AtLeastOneOf(await FilesRoots.ResolveAsync(toolSettingsService, defaultWriteFolder, context));

    private static IReadOnlyList<FileSearchRoot> AtLeastOneOf(FileSearchRootSet roots) => roots.Roots.Count > 0
        ? roots.Roots
        : throw new ToolExecutionBlockedException(TB("None of the folders chosen in this chat can be reached right now, so AI Studio did not read the file."));

    /// <summary>
    /// Reads the path the model passed, and finds the file it names.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentException">The path is missing or invalid, or names no file the tools may read.</exception>
    public static FileSearchFile ReadFile(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions)
    {
        var path = ToolArgumentReader.ReadRequiredString(arguments, PATH_ARGUMENT);
        if (path.Length > MAX_PATH_CHARACTERS)
            throw new ArgumentException($"Argument '{PATH_ARGUMENT}' must be at most {MAX_PATH_CHARACTERS} characters long, but had {path.Length}.");

        if (path.Any(char.IsControl))
            throw new ArgumentException($"Argument '{PATH_ARGUMENT}' must not contain control characters such as line breaks.");

        if (FileSearchRoots.TryResolveFile(roots, path, exclusions, out var file, out var issue) && file is not null)
            return file;

        throw new ArgumentException(issue switch
        {
            FileSearchFileIssue.UNKNOWN_FOLDER => $"Argument '{PATH_ARGUMENT}' must begin with the label of one of the listed folders and a slash, but '{path}' begins with none of {string.Join(", ", roots.Select(root => $"'{root.Label}'"))}.",
            FileSearchFileIssue.INVALID_PATH => $"Argument '{PATH_ARGUMENT}' holds '{path}', whose part behind the label is no path inside the folder: it is absolute, holds a '..', or begins with '~'.",
            FileSearchFileIssue.LEADS_OUTSIDE => $"The path '{path}' leads outside of its folder through a link, which the tool does not follow.",
            FileSearchFileIssue.NOT_FOUND => $"No file exists at '{path}'. find_files finds a file by its name.",
            FileSearchFileIssue.NOT_A_FILE => $"The path '{path}' names a folder, not a file. find_files lists the files inside it.",
            FileSearchFileIssue.LEFT_OUT => $"The file '{path}' is hidden, or excluded in the settings of the tools, so it stays out of reach.",
            FileSearchFileIssue.NONE => throw new UnreachableException($"The path '{path}' names a file, but the file was not returned."),
            _ => throw new UnreachableException($"The path '{path}' names no file, but for no known reason ({issue}).")
        });
    }

    /// <summary>
    /// Finds the local data sources which hold the file, and checks that the provider of the call may see what they hold.
    /// </summary>
    /// <remarks>
    /// A file in a local data source is as sensitive as that data source says, see LocalFileRequirements. Nothing of it is
    /// read for a provider below its level, not even its outline.
    /// </remarks>
    /// <param name="context">The call.</param>
    /// <param name="file">The file to read.</param>
    /// <returns>What the data sources which hold the file demand.</returns>
    /// <exception cref="ToolExecutionBlockedException">The provider may not see the data sources which hold the file.</exception>
    public static DataSourceRequirements DataSourcesOf(ToolExecutionContext context, FileSearchFile file) => CheckDataSources(context.SettingsManager, context.ProviderConfidence, file.FullPath);

    /// <summary>
    /// Finds the local data sources which hold the file for the confirmation of a call, and refuses the call as its run would.
    /// </summary>
    /// <param name="context">What the call would run with.</param>
    /// <param name="file">The file to read.</param>
    /// <returns>What the data sources which hold the file demand.</returns>
    /// <exception cref="ToolExecutionBlockedException">The provider may not see the data sources which hold the file.</exception>
    public static DataSourceRequirements DataSourcesOf(ToolCallDescriptionContext context, FileSearchFile file) => CheckDataSources(context.SettingsManager, context.ProviderConfidence, file.FullPath);

    private static DataSourceRequirements CheckDataSources(SettingsManager settingsManager, ConfidenceLevel providerConfidence, params IReadOnlyList<string> filePaths)
    {
        var dataSources = LocalFileRequirements.Create(settingsManager.ConfigurationData).Of(filePaths);
        if (!providerConfidence.AllowsDataSourceConfidenceLevel(dataSources.Confidence))
            throw new ToolExecutionBlockedException(TB("The file lies in a data source which the current AI model may not see, so AI Studio did not read it."));

        return dataSources;
    }

    /// <summary>
    /// Refuses the call of a tool which reads text before its confirmation, for what OpenAsync refuses without looking into
    /// the file.
    /// </summary>
    /// <remarks>
    /// Whether AI Studio has the transcript of a recording shows only once it read the whole recording, so that stays with
    /// the run.
    /// </remarks>
    /// <param name="context">What the call would run with.</param>
    /// <param name="file">The file the model named.</param>
    /// <exception cref="ToolExecutionBlockedException">The provider may not see the data sources which hold the file.</exception>
    /// <exception cref="FileUnreadableException">The file is an image.</exception>
    public static void CheckReadable(ToolCallDescriptionContext context, FileSearchFile file)
    {
        RefuseImage(context.SettingsManager, context.OfferedToolDefinitions, file);
        _ = DataSourcesOf(context, file);
    }

    /// <summary>
    /// Finds what a tool which reads text reads for a file, and checks that the provider of the call may see it.
    /// </summary>
    /// <remarks>
    /// The one place where the tools which read text learn what they read, so a recording and an image mean the same to
    /// all of them. An image is refused, since another tool describes it. Of a recording, the tools read the transcript,
    /// but they never make one: a transcription may cost money and sends the recording to a provider, which the user
    /// confirms for itself. What a transcript holds goes through the filter of the runtime as the content of every file,
    /// and is reported under the recording, which is the file the user knows.
    /// </remarks>
    /// <param name="transcripts">Finds the transcripts of recordings.</param>
    /// <param name="context">The call.</param>
    /// <param name="roots">The folders the tools reach, see RootsOfAsync.</param>
    /// <param name="file">The file the model named.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What to read.</returns>
    /// <exception cref="ToolExecutionBlockedException">The provider may not see the data sources which hold the file.</exception>
    /// <exception cref="FileUnreadableException">The file is an image, or a recording without a transcript.</exception>
    public static async Task<ReadableFile> OpenAsync(FileTranscriptService transcripts, ToolExecutionContext context, IReadOnlyList<FileSearchRoot> roots, FileSearchFile file, CancellationToken token)
    {
        RefuseImage(context.SettingsManager, context.OfferedToolDefinitions, file);
        var dataSources = DataSourcesOf(context, file);
        if (!PersistentMediaTranscript.IsMediaPath(file.FullPath))
            return new ReadableFile(file.FullPath, false, dataSources);

        var transcript = await transcripts.FindAsync(file, roots, FilesToolSettings.ReadExclusions(context.SettingsValues), token);
        return ReadableTranscriptOf(context, file, transcript, token);
    }

    /// <summary>
    /// Takes the transcript which AI Studio found or made for what the tools read of a recording, and checks that the
    /// provider of the call may see it.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="recording">The recording.</param>
    /// <param name="transcript">Where its transcript is, or why there is none.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What to read.</returns>
    /// <exception cref="ToolExecutionBlockedException">The provider may not see the data sources which hold the transcript.</exception>
    /// <exception cref="FileUnreadableException">There is no transcript, or it cannot be read.</exception>
    public static ReadableFile ReadableTranscriptOf(ToolExecutionContext context, FileSearchFile recording, PersistentMediaTranscriptResult transcript, CancellationToken token)
    {
        if (transcript.Status is not PersistentMediaTranscriptStatus.READY)
            throw transcript.Status switch
            {
                PersistentMediaTranscriptStatus.CANCELLED => new OperationCanceledException(token),
                PersistentMediaTranscriptStatus.NO_PROVIDER => MissingTranscript(context),
                PersistentMediaTranscriptStatus.SOURCE_UNREADABLE => FilePartFailures.FailureOf(FileExtractionErrorCode.FILE_NOT_READABLE, null),
                PersistentMediaTranscriptStatus.TRANSCRIPT_UNREADABLE => new FileUnreadableException("The file is a recording. AI Studio found its transcript, but could not read it, e.g., for lack of permission."),
                PersistentMediaTranscriptStatus.NO_AUDIBLE_SIGNAL => new FileUnreadableException("The recording is silent, so there is nothing to transcribe."),
                PersistentMediaTranscriptStatus.EMPTY => new FileUnreadableException("The transcription provider returned no text for the recording, e.g., because nobody speaks in it."),
                PersistentMediaTranscriptStatus.SOURCE_CHANGED => new FileUnreadableException("The recording changed while it was transcribed, so AI Studio did not keep the transcript."),
                PersistentMediaTranscriptStatus.REJECTED => new FileUnreadableException("The transcription provider refused the recording. AI Studio told the user why."),
                PersistentMediaTranscriptStatus.STORE_FAILED => new FileUnreadableException("The recording was transcribed, but AI Studio could not store the transcript. AI Studio told the user why."),
                PersistentMediaTranscriptStatus.TRANSCRIPTION_FAILED => FailureOf(transcript.ErrorCode),
                _ => throw new UnreachableException($"A transcript is missing, but for no known reason ({transcript.Status}).")
            };

        // A transcript next to the recording may be a data source of its own, with a stricter level than the recording has:
        return new ReadableFile(transcript.TranscriptPath, true, CheckDataSources(context.SettingsManager, context.ProviderConfidence, recording.FullPath, transcript.TranscriptPath));
    }

    /// <summary>
    /// Why a recording could not be transcribed, for the model: what the media pipeline knows about the file, or only that
    /// it failed, since the words of the provider go to the user.
    /// </summary>
    /// <param name="code">Why the media pipeline failed, or null when it did not or nobody knows.</param>
    private static FileUnreadableException FailureOf(MediaJobErrorCode? code) => new(code switch
    {
        MediaJobErrorCode.NO_AUDIO_TRACK => "The file holds no sound, so there is nothing to transcribe.",
        MediaJobErrorCode.NOT_MEDIA or MediaJobErrorCode.UNSAFE_FILE => "The content of the file is neither audio nor video.",
        MediaJobErrorCode.UNKNOWN_FORMAT or MediaJobErrorCode.DAMAGED_CONTAINER => "The recording is damaged, or its format is unknown, so it cannot be transcribed.",
        MediaJobErrorCode.UNSUPPORTED_CONTAINER or MediaJobErrorCode.UNSUPPORTED_CODEC or MediaJobErrorCode.UNSUPPORTED_OPUS_MAPPING => "AI Studio does not support the format of the recording, so it cannot be transcribed.",
        _ => "The recording could not be transcribed. AI Studio told the user why."
    });

    /// <summary>
    /// Says that a recording has no transcript yet, and which tool makes one in this chat, or why none does.
    /// </summary>
    /// <remarks>
    /// Without the reason, the model would tell the user that AI Studio cannot transcribe recordings at all.
    /// </remarks>
    /// <param name="context">The call.</param>
    private static FileUnreadableException MissingTranscript(ToolExecutionContext context)
    {
        const string MISSING = "The file is a recording, which this tool reads by its transcript, and AI Studio has no transcript of it.";
        if (context.OfferedToolDefinitions.Any(definition => definition.Id is ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID))
            return new FileUnreadableException($"{MISSING} {ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID} makes one.");

        return new FileUnreadableException(string.IsNullOrWhiteSpace(context.SettingsManager.ConfigurationData.App.UseTranscriptionProvider)
            ? $"{MISSING} No transcription provider is chosen in the app settings, so nobody can make one."
            : $"{MISSING} The transcription provider chosen in the app settings may not hear what this chat works with.");
    }

    /// <summary>
    /// What a provider has to meet which gets a file for another one, such as one which describes an image or transcribes a
    /// recording: everything the chat demands, the minimum of the collection, and what the data sources which hold the
    /// file demand.
    /// </summary>
    /// <remarks>
    /// The request may hold something of the chat, such as a question about an image. Even without that, somebody whose
    /// chat only continues with a provider of a certain confidence expects as much of everybody who gets a file from it.
    /// </remarks>
    /// <param name="chatThread">The chat.</param>
    /// <param name="minimumConfidence">The provider confidence the collection needs.</param>
    /// <param name="dataSources">What the data sources which hold the file demand.</param>
    public static ChatRestrictions RestrictionsOf(ChatThread chatThread, ConfidenceLevel minimumConfidence, DataSourceRequirements dataSources) => chatThread.CaptureRestrictions()
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = minimumConfidence })
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = dataSources.Confidence, DataSecurity = dataSources.Security });

    /// <summary>
    /// Tells the user who confirms a call that the AI gets the transcript of a recording.
    /// </summary>
    /// <param name="sentences">The description of the call.</param>
    /// <param name="file">The file the call reads.</param>
    public static void AddTranscriptNote(List<ToolCallSentence> sentences, FileSearchFile file)
    {
        if (PersistentMediaTranscript.IsMediaPath(file.FullPath))
            sentences.Add(new ToolCallSentence(TB("The file is a recording, so the AI gets its transcript.")));
    }

    /// <summary>
    /// Refuses an image for a tool which reads text, and says how images are read in this chat, or why they are not.
    /// </summary>
    /// <remarks>
    /// Without the reason, the model would tell the user that AI Studio cannot read images at all. An image of a type
    /// which no tool reads, such as HEIC, goes on to the runtime, whose refusal says just that.
    /// </remarks>
    /// <param name="settingsManager">The settings, which say whether the AI gets images at all.</param>
    /// <param name="offeredToolDefinitions">The tools offered in the request of the call.</param>
    /// <param name="file">The file to read.</param>
    /// <exception cref="FileUnreadableException">The file is an image.</exception>
    private static void RefuseImage(SettingsManager settingsManager, IReadOnlyList<ToolDefinition> offeredToolDefinitions, FileSearchFile file)
    {
        if (!FileTypes.IsAllowedPath(file.FullPath, FileTypes.MODEL_IMAGE))
            return;

        if (offeredToolDefinitions.Any(definition => definition.Id is ToolSelectionRules.READ_IMAGE_TOOL_ID))
            throw new FileUnreadableException($"The file is an image, which this tool does not read. {ToolSelectionRules.READ_IMAGE_TOOL_ID} reads images.");

        throw new FileUnreadableException(settingsManager.ConfigurationData.App.ImageInputMode is ImageInputMode.DISABLED
            ? "The file is an image, and the app settings let the AI get no images."
            : "The file is an image, and none of the AI models configured in AI Studio reads images and may see what this chat works with.");
    }

    /// <summary>
    /// The provider confidence a chat demands from now on, once it holds something of the file: the minimum of the
    /// collection, or that of a data source which holds the file, whichever is higher.
    /// </summary>
    /// <param name="dataSources">What the data sources which hold the file demand.</param>
    /// <param name="context">The call.</param>
    public static ConfidenceLevel RequiredConfidenceOf(DataSourceRequirements dataSources, ToolExecutionContext context) => dataSources.Confidence > context.MinimumProviderConfidence ? dataSources.Confidence : context.MinimumProviderConfidence;

    /// <summary>
    /// Where a chat may send data from now on, once it holds something of the file.
    /// </summary>
    /// <remarks>
    /// The path alone tells something about the user, so even a result without content restricts the chat as the names of
    /// files found do, see FindFilesTool.GetOutboundDataRequirement. Of two equally strict levels, the data source is
    /// named, since it restricts the chat whatever the settings of the tools say.
    /// </remarks>
    /// <param name="dataSources">What the data sources which hold the file demand.</param>
    /// <param name="context">The call.</param>
    public static OutboundDataRequirement RequiredOutboundDataOf(DataSourceRequirements dataSources, ToolExecutionContext context)
    {
        var restriction = FilesToolSettings.ReadOutboundDataRestriction(context.SettingsValues.GetValueOrDefault(FilesToolSettings.OUTBOUND_DATA_RESTRICTION_SETTING));
        return dataSources.OutboundData.StricterOf(FindFilesTool.GetOutboundDataRequirement(fileCount: 1, restriction));
    }

    /// <summary>
    /// The path of a file as the model may read it: its display path, after the prompt injection filter.
    /// </summary>
    /// <param name="guardService">The prompt injection filter.</param>
    /// <param name="file">The file.</param>
    /// <param name="reportingScope">The action the path is filtered for.</param>
    public static async Task<string> ShownPathAsync(PromptInjectionGuardService guardService, FileSearchFile file, PromptInjectionReportingScope reportingScope) =>
        (await guardService.SanitizeAsync([new PromptInjectionText(file.DisplayPath, PromptInjectionSource.FileNames(file.Root.Label))], reportingScope))[0];

    /// <summary>
    /// The message which tells that the context window has no room for what the tool would return.
    /// </summary>
    public static string NoRoomMessage() => TB("The context window of the current AI model is nearly full, so AI Studio did not read the file. A new chat has room for it.");

    /// <summary>
    /// The unit a part of a file of this type counts, as far as its extension tells, for the user who confirms a call: the
    /// runtime tells the unit only while it reads.
    /// </summary>
    /// <remarks>
    /// The pages of a Word file are estimated, but they are pages to the user all the same.
    /// </remarks>
    /// <param name="path">The path of the file.</param>
    public static FileReadUnit UnitOfType(string path)
    {
        if (FileTypes.IsAllowedPath(path, FileTypes.PDF, FileTypes.ONENOTE, FileTypes.WORD))
            return FileReadUnit.PAGE;

        if (FileTypes.IsAllowedPath(path, FileTypes.POWER_POINT))
            return FileReadUnit.SLIDE;

        return FileTypes.IsAllowedPath(path, FileTypes.SPREADSHEET) ? FileReadUnit.ROW : FileReadUnit.LINE;
    }
}