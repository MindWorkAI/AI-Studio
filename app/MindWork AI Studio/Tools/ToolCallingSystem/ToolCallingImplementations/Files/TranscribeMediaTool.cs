using System.Text.Json;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Gets the transcript of an audio or video file on the computer of the user, and lets a provider make one when there is
/// none yet.
/// </summary>
/// <remarks>
/// The one tool of the collection which starts a transcription. That costs time and maybe money, and it sends what people
/// said to a provider, so the user confirms it for itself: who allows Read File for a whole chat did not allow that, see
/// ApprovalRequirement. The other tools read the transcript once it is there, see FilesToolReading.OpenAsync.<br/><br/>
/// The provider which hears the recording has to meet everything the chat, the collection, and the data sources which
/// hold the recording demand, and the confirmation names it. A transcript is kept for a while and belongs to the content
/// of the recording, so no provider hears the same recording twice, whoever asks for it, see FileTranscriptService.
/// <br/><br/>
/// The result is the beginning of the transcript, read through the filter of the runtime as every other file, and the
/// arguments with which Read File reads on, see FilesToolPartReading.
/// </remarks>
public sealed class TranscribeMediaTool(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, RustService rustService, FileTranscriptService transcripts, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger<TranscribeMediaTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(TranscribeMediaTool).Namespace, nameof(TranscribeMediaTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(TranscribeMediaTool).Namespace, nameof(TranscribeMediaTool));

    private readonly FilesToolPartReading reading = new(rustService, contextWindowRoom, guardService, logger);

    private const string PATH_ARGUMENT = FilesToolReading.PATH_ARGUMENT;

    /// <summary>
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Get the transcript of an audio or video file on the computer of the user, e.g., of an interview, a meeting, or a lecture. When AI Studio has no transcript of the recording yet, a transcription provider makes one. Returns the beginning of the transcript, and the arguments with which read_file reads on.";

    /// <summary>
    /// The types of recordings the tool transcribes, as a text for the model.
    /// </summary>
    private static readonly string MEDIA_TYPES = string.Join(", ", [..FileTypes.AUDIO.FilterExtensions, ..FileTypes.VIDEO.FilterExtensions]);

    /// <summary>
    /// Words the rules the model follows when it transcribes recordings.
    /// </summary>
    /// <remarks>
    /// The rules which all Files tools share stand in the instructions of the collection, see FilesToolCollection, and
    /// the rule about web search follows WebSearchFirstRule, as for Read File.
    /// </remarks>
    /// <param name="endsWebSearch">Whether a transcript takes away a web search which the request offers.</param>
    internal static string BuildSystemPromptInstructions(bool endsWebSearch)
    {
        var webSearchRule = endsWebSearch ? WebSearchFirstRule.Build("Transcribing recordings makes", "transcribe recordings") : string.Empty;
        return $"""
                Use `transcribe_media` to learn what is said in an audio or video file on the computer of the user, e.g., one which `find_files` found or one the user named, when a request of the user calls for it.
                - A transcription may take minutes and cost the user money, so transcribe only the recordings a request needs. AI Studio keeps the transcripts, so a recording is transcribed once, and calling the tool for it again returns the same transcript.
                - The result holds the beginning of the transcript, which is all of a short one. When `has_more` is true, `next` holds the arguments with which `read_file` reads on.
                - To answer a question about a long recording, find the place with `search_in_file` instead of reading the whole transcript. It takes the path of the recording.
                - A transcript holds the spoken words only. It has no times, so never name the minute at which something was said, and it usually does not tell who speaks. Names, terms, and numbers may be misheard, so say so when your answer depends on one.
                - Of a video, you learn what is said, not what the picture shows.
                - Name the recording which your answer draws on.{webSearchRule}
                """;
    }

    public string ImplementationKey => ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID,
        ImplementationKey = ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, as for Find Files:
        VisibleIn = new ToolVisibilityDefinition
        {
            AllowedComponents = [Components.CHAT, Components.AGENT_MODE]
        },

        // The minimum provider confidence is that of the collection, see FilesToolCollection:
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FilesToolSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),

        // The default restriction ends web search, see ResolveSystemPromptInstructionsAsync:
        SystemPromptInstructions = BuildSystemPromptInstructions(endsWebSearch: true),
        Function = new ToolFunctionDefinition
        {
            Name = ToolSelectionRules.TRANSCRIBE_MEDIA_TOOL_ID,
            DescriptionForLLM = DESCRIPTION,
            Parameters = BuildParameters()
        }
    };

    /// <inheritdoc />
    /// <remarks>
    /// Stays out of the request while no transcription provider may hear what the chat works with. The transcripts which
    /// AI Studio has already stay within reach of the other tools.
    /// </remarks>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var restrictions = FilesToolReading.RestrictionsOf(context.ChatThread, context.MinimumProviderConfidence, DataSourceRequirements.NONE);
        if (transcripts.GetUsableProvider(restrictions) is null)
            return null;

        return await FilesToolReading.ResolveFunctionAsync(toolSettingsService, defaultWriteFolder, definition, context);
    }

    /// <inheritdoc />
    public async ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        BuildSystemPromptInstructions(endsWebSearch: await FilesToolReading.EndsWebSearchAsync(toolSettingsService, definition, context));

    private static JsonElement BuildParameters() => ToolParameterSchemaBuilder.Create()
        .RequiredString(PATH_ARGUMENT, $"{FilesToolReading.PATH_DESCRIPTION} The file has to be a recording of one of these types: {MEDIA_TYPES}.")
        .Build();

    public string Icon => AppIcons.TRANSCRIBE_MEDIA;

    // Anybody may have said an instruction into a recording, or put one into a file which claims to be a transcript:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The recording goes to the transcription provider which the user or the organization configured, and nowhere else:
    public ToolOutboundData OutboundData => ToolOutboundData.CONFIGURED_SERVICE;

    // Reading the files of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows which recording the model asked for, which is what the user confirmed anyway:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Transcribe Audio and Video");

    public string GetDescription() => TA("Lets the AI learn what is said in the audio and video files on your computer. The transcription provider from the app settings transcribes them. You confirm every call.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDefaultValue(fieldName);

    public bool IsSettingsFieldVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => FilesToolSettingsFields.IsVisible(fieldName, settingsValues);

    // The warnings concern the settings of all Files tools, which Find Files reports once for the whole collection.

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FilesToolSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    /// <remarks>
    /// Names the recording by its full path, which the model never sees, and the provider which hears it. Whether AI Studio
    /// has a transcript already shows only once it read the whole recording, so the confirmation says what happens in
    /// either case instead of keeping the user waiting for it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var recording = ReadRecording(arguments, await FilesToolReading.RootsOfAsync(toolSettingsService, defaultWriteFolder, context), FilesToolSettings.ReadExclusions(context.SettingsValues));
        var dataSources = FilesToolReading.DataSourcesOf(context, recording);
        var provider = transcripts.GetUsableProvider(FilesToolReading.RestrictionsOf(context.ChatThread, context.MinimumProviderConfidence, dataSources));

        List<ToolCallSentence> sentences = [new(TB("The AI wants to get the transcript of the recording '{0}'."), [ToolCallValue.OfPath(recording.FullPath)])];
        if (provider is null)
            sentences.Add(new ToolCallSentence(TB("No transcription provider is configured which may hear this recording, so AI Studio can only use a transcript it already has.")));
        else
        {
            // A provider which runs one model only, such as a local one, has no name for it:
            sentences.Add(provider.Model.IsSystemModel
                ? new ToolCallSentence(TB("AI Studio sends the sound of the recording to the provider '{0}', which transcribes it."), [ToolCallValue.Of(provider.Name)])
                : new ToolCallSentence(TB("AI Studio sends the sound of the recording to the model '{0}' of the provider '{1}', which transcribes it."), [ToolCallValue.Of(provider.Model.ToString()), ToolCallValue.Of(provider.Name)]));

            sentences.Add(new ToolCallSentence(TB("When AI Studio already has a transcript of this recording, it uses that one and sends nothing.")));
        }

        return new ToolCallDescription(sentences);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var roots = await FilesToolReading.RootsOfAsync(toolSettingsService, defaultWriteFolder, context);
        var exclusions = FilesToolSettings.ReadExclusions(context.SettingsValues);
        var recording = ReadRecording(arguments, roots, exclusions);
        var dataSources = FilesToolReading.DataSourcesOf(context, recording);

        // Nobody should wait and pay for a transcript which the model then has no room for:
        var room = await this.reading.MeasureRoomAsync(context, token);
        var provider = transcripts.GetUsableProvider(FilesToolReading.RestrictionsOf(context.ChatThread, context.MinimumProviderConfidence, dataSources));
        var transcript = await transcripts.FindOrCreateAsync(recording, roots, exclusions, provider, (phase, share) => context.ReportProgress(new ToolProgress(phase.Name, share)), token);
        logger.LogInformation("The transcript of a recording was requested. ToolCallId={ToolCallId}, Status={Status}, WasReused={WasReused}, ErrorCode={ErrorCode}", context.ToolCallId, transcript.Status, transcript.Reused, transcript.ErrorCode);

        if (transcript.Status is PersistentMediaTranscriptStatus.NO_PROVIDER)
            throw new ToolExecutionBlockedException(TB("No transcription provider is configured which may hear this recording, so AI Studio did not transcribe it."));

        //
        // The words of a provider about its failure, such as a rejected API key, concern the user and may hold anything, so
        // the model learns only that it failed:
        //
        if (transcript.Status is PersistentMediaTranscriptStatus.TRANSCRIPTION_FAILED or PersistentMediaTranscriptStatus.REJECTED or PersistentMediaTranscriptStatus.STORE_FAILED)
            await MessageBus.INSTANCE.SendError(new DataErrorMessage(AppIcons.VOICE_TRANSCRIPTION, string.Format(TB("AI Studio could not transcribe the recording '{0}': {1}"), Path.GetFileName(recording.FullPath), transcript.UserMessage)));

        var readable = FilesToolReading.ReadableTranscriptOf(context, recording, transcript, token);
        return await this.reading.ReadAsync(context, recording, readable, new FilePartRequest(), room, token);
    }

    /// <summary>
    /// Reads which recording the model asked for.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The audio or video file.</returns>
    /// <exception cref="ArgumentException">The path is missing or invalid, or names no recording the tools may read.</exception>
    internal static FileSearchFile ReadRecording(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions)
    {
        var file = FilesToolReading.ReadFile(arguments, roots, exclusions);
        return PersistentMediaTranscript.IsMediaPath(file.FullPath)
            ? file
            : throw new ArgumentException($"Argument '{PATH_ARGUMENT}' must name a recording of one of these types: {MEDIA_TYPES}. The file it names is of another type.");
    }
}