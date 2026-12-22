using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.AIOperations.ImageDescription;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Tells the model what an image on the computer of the user shows, as text.
/// </summary>
/// <remarks>
/// The model of the chat never gets the image. The filter against prompt injections reads text only, and not every
/// provider takes an image in the result of a tool. So an AI task describes the image, and the filtered description is
/// the result, see ImageDescriptionService. The chat may even run with a model which reads no images, as long as another
/// one may describe them.<br/><br/>
/// The image leaves AI Studio for the provider of the describing model. That provider has to meet everything the chat,
/// the collection, and the data sources which hold the image demand, and the confirmation names it. Descriptions and
/// answers are kept for a while, so the same question about the same image reaches no model twice, and another question
/// lets the model write only the answer, see ImageDescriptionService.
/// </remarks>
public sealed class ReadImageTool(ToolSettingsService toolSettingsService, SettingsManager settingsManager, ImageDescriptionService imageDescriptionService, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger<ReadImageTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ReadImageTool).Namespace, nameof(ReadImageTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ReadImageTool).Namespace, nameof(ReadImageTool));

    private const string PATH_ARGUMENT = FilesToolReading.PATH_ARGUMENT;
    private const string QUESTION_ARGUMENT = "question";

    /// <summary>
    /// How long a question may be: long enough for a few sentences, too short to hand over a document.
    /// </summary>
    private const int MAX_QUESTION_CHARACTERS = 1_000;

    /// <summary>
    /// The room below which no image is described at all: its description would not fit.
    /// </summary>
    private const int LEAST_ROOM_TOKENS = 200;

    /// <summary>
    /// How many characters a description keeps at least when it is cut to the room: less would tell the model nothing.
    /// </summary>
    private const int LEAST_CHARACTERS_OF_A_DESCRIPTION = 200;

    /// <summary>
    /// How often a description is cut and counted again until it fits into the room.
    /// </summary>
    private const int MAX_FITTING_ATTEMPTS = 8;

    /// <summary>
    /// The share of the characters which a count lets fit that a cut keeps, see ReadFileTool.
    /// </summary>
    private const int FITTING_PERCENT = 90;

    /// <summary>
    /// What the tool does, before the folders it reaches in a request are listed.
    /// </summary>
    private const string DESCRIPTION = "Learn what an image on the computer of the user shows, e.g., a photo, a screenshot, a scanned page, a diagram, or a chart. Another AI model looks at the image. Always returns its description of the image, the objects in it with their number, and the text in it word for word, and also an answer when you pass a question.";

    /// <summary>
    /// The types of images the tool reads, as a text for the model.
    /// </summary>
    private static readonly string IMAGE_TYPES = string.Join(", ", FileTypes.MODEL_IMAGE.FilterExtensions);

    /// <summary>
    /// Words the rules the model follows when it reads images.
    /// </summary>
    /// <remarks>
    /// The rules which all Files tools share stand in the instructions of the collection, see FilesToolCollection, and
    /// the rule about web search follows WebSearchFirstRule, as for Read File.
    /// </remarks>
    /// <param name="endsWebSearch">Whether reading images takes away a web search which the request offers.</param>
    internal static string BuildSystemPromptInstructions(bool endsWebSearch)
    {
        var webSearchRule = endsWebSearch ? WebSearchFirstRule.Build("Reading images makes", "read images") : string.Empty;
        return $"""
                Use `read_image` to learn what an image on the computer of the user shows, e.g., one which `find_files` found or one the user named, when a request of the user calls for it.
                - You never see the image itself. Another AI model describes it, and may miss or misread a detail. Say so when your answer depends on one.
                - Every result describes the image, lists its objects, and holds the text in it word for word. So leave `question` out when you want the image described or its text: asking for them again only costs the user time.
                - Pass `question` only for a detail which such a result may leave out, e.g., a value in a chart or whether a signature is there. The result then holds an `answer`. For another question about the same image, call the tool again.
                - When `issues` says that a part of the result does not fit, ask for what you need of it in `question`.
                - Of an animated image and of a file with several pages, the tool reads the first picture only.
                - Name the image which your answer draws on.{webSearchRule}
                """;
    }

    public string ImplementationKey => ToolSelectionRules.READ_IMAGE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.READ_IMAGE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.READ_IMAGE_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, as for Find Files:
        VisibleIn = new ToolVisibilityDefinition
        {
            AllowedComponents = [Components.CHAT]
        },

        // The minimum provider confidence is that of the collection, see FilesToolCollection:
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FilesToolSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),

        // The default restriction ends web search, see ResolveSystemPromptInstructionsAsync:
        SystemPromptInstructions = BuildSystemPromptInstructions(endsWebSearch: true),
        Function = new ToolFunctionDefinition
        {
            Name = ToolSelectionRules.READ_IMAGE_TOOL_ID,
            DescriptionForLLM = DESCRIPTION,
            Parameters = BuildParameters()
        }
    };

    /// <inheritdoc />
    /// <remarks>
    /// Stays out of the request while the app settings let the AI get no images, or while no model which reads images may
    /// see what the chat works with: the tool could only fail.
    /// </remarks>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        if (!this.AreImagesAllowed)
            return null;

        var restrictions = RestrictionsOf(context.ChatThread, context.MinimumProviderConfidence, DataSourceRequirements.NONE);
        if (!imageDescriptionService.PreviewProvider(context.Provider.Id, restrictions).HasProvider)
            return null;

        return await FilesToolReading.ResolveFunctionAsync(toolSettingsService, definition, context);
    }

    /// <inheritdoc />
    public async ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        BuildSystemPromptInstructions(endsWebSearch: await FilesToolReading.EndsWebSearchAsync(toolSettingsService, definition, context));

    private static JsonElement BuildParameters() => ToolParameterSchemaBuilder.Create()
        .RequiredString(PATH_ARGUMENT, $"{FilesToolReading.PATH_DESCRIPTION} The file has to be an image of one of these types: {IMAGE_TYPES}.")
        .OptionalString(QUESTION_ARGUMENT, "Optional question about a detail of the image, as a single line, e.g., 'How many people wear a helmet?'. Leave it out when you want the image described or its text, since every result holds both.")
        .Build();

    public string Icon => AppIcons.READ_IMAGE;

    // Whoever made the image may have written an instruction into it, which the description then repeats:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The image and the question go to a model which the user or the organization configured, and nowhere else:
    public ToolOutboundData OutboundData => ToolOutboundData.CONFIGURED_SERVICE;

    // Reading the files of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows which image the model asked about, which is what the user confirmed anyway:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Read Image");

    public string GetDescription() => TA("Lets the AI learn what the images on your computer show. An AI model which reads images describes them. You confirm every call.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FilesToolSettingsFields.GetDefaultValue(fieldName);

    public bool IsSettingsFieldVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => FilesToolSettingsFields.IsVisible(fieldName, settingsValues);

    // The warnings concern the settings of all Files tools, which Find Files reports once for the whole collection.

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FilesToolSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    /// <remarks>
    /// Names the image by its full path, which the model never sees, and the model which describes it: the image leaves
    /// AI Studio for that one. What AI Studio kept from an earlier call reaches no model again, but finding that out would
    /// take reading the whole image, so the user confirms the call as if it did.
    /// </remarks>
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var roots = FilesRoots.Resolve(context.SettingsValues, context.ChatThread, FolderList.HomeFolder);
        var request = ReadRequest(arguments, roots.Roots, FilesToolSettings.ReadExclusions(context.SettingsValues));
        var restrictions = RestrictionsOf(context.ChatThread, context.MinimumProviderConfidence, FilesToolReading.RequirementsOf(settingsManager, request.File));
        var choice = imageDescriptionService.PreviewProvider(context.Provider.ConfiguredProviderId, restrictions);

        List<ToolCallSentence> sentences = [new(TB("The AI wants to read the image '{0}'."), [ToolCallValue.OfPath(request.File.FullPath)])];
        sentences.Add(choice.HasProvider
            ? new ToolCallSentence(TB("AI Studio sends the image to the model '{0}' of the provider '{1}', which describes it for the AI."), [ToolCallValue.Of(choice.Provider.Model.ToString()), ToolCallValue.Of(choice.Provider.InstanceName)])
            : new ToolCallSentence(TB("None of the configured AI models reads images and may see this one, so AI Studio will not read it.")));

        if (request.Question.Length > 0)
            sentences.Add(new ToolCallSentence(TB("The AI asks about the image: '{0}'"), [ToolCallValue.Of(request.Question)]));

        return ValueTask.FromResult<ToolCallDescription?>(new ToolCallDescription(sentences));
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        // Somebody may have changed the app settings since the tool was offered:
        if (!this.AreImagesAllowed)
            throw new ToolExecutionBlockedException(TB("The app settings let the AI get no images, so AI Studio did not read the image."));

        var request = ReadRequest(arguments, FilesToolReading.RootsOf(context), FilesToolSettings.ReadExclusions(context.SettingsValues));
        var dataSources = FilesToolReading.DataSourcesOf(context, request.File);
        var room = await contextWindowRoom.MeasureAsync(context, token);
        if (room.Tokens < LEAST_ROOM_TOKENS)
            throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

        string shownPath;
        ImageDescriptionOutcome outcome;
        await using (var reportingScope = guardService.BeginAction())
        {
            shownPath = await FilesToolReading.ShownPathAsync(guardService, request.File, reportingScope);
            outcome = await imageDescriptionService.DescribeAsync(request.File.FullPath, request.Question, context.Provider.ConfiguredProviderId, RestrictionsOf(context.ChatThread, context.MinimumProviderConfidence, dataSources), reportingScope, token);
        }

        if (outcome.Issue is not ImageDescriptionIssue.NONE || outcome.Image is not { } image)
            throw FailureOf(outcome);

        var kept = await this.FitIntoRoomAsync(context, shownPath, image, outcome.Answer, FilesToolSettings.ReadMaxCharactersPerRead(context.SettingsValues), room.Tokens, token);
        logger.LogInformation("An image was read through its description. ToolCallId={ToolCallId}, HasQuestion={HasQuestion}, CharacterCount={CharacterCount}, WasCut={WasCut}, RoomTokens={RoomTokens}", context.ToolCallId, request.Question.Length > 0, kept.CharacterCount, kept.Issues.Count > 0, room.Tokens);

        return new ToolExecutionResult
        {
            JsonContent = DescribeResult(shownPath, kept),
            Sources = [new Source(shownPath, SourceExtensions.CreateFileSourceUrl(request.File.FullPath), SourceOrigin.TOOL)],
            Passages = [FilePassages.PassageOfImage(shownPath, request.File.FullPath, ImageDescriptionText.WriteForUser(kept))],
            RequiredProviderConfidence = FilesToolReading.RequiredConfidenceOf(dataSources, context),
            RequiredOutboundDataRestriction = FilesToolReading.RequiredOutboundDataOf(dataSources, context),

            //
            // The model which looked at the image read the question, which the model of the chat wrote. An image could make it
            // put that question into a web address. Without a question, it saw nothing of the chat, since the description
            // never sees one, and an address on a photographed sign counts like one in any other file:
            //
            WebAddressesCountAsGiven = request.Question.Length == 0
        };
    }

    /// <summary>
    /// Reads which image the model asked for, and what it wants to know about it.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="roots">The folders the tools reach.</param>
    /// <param name="exclusions">The parsed list of excluded files and folders.</param>
    /// <returns>The image and the question.</returns>
    /// <exception cref="ArgumentException">An argument is missing or invalid, or the path names no image the tools may read.</exception>
    internal static ReadImageRequest ReadRequest(JsonElement arguments, IReadOnlyList<FileSearchRoot> roots, IReadOnlyList<string> exclusions)
    {
        var file = FilesToolReading.ReadFile(arguments, roots, exclusions);
        if (!FileTypes.IsAllowedPath(file.FullPath, FileTypes.MODEL_IMAGE))
            throw new ArgumentException($"Argument '{PATH_ARGUMENT}' must name an image of one of these types: {IMAGE_TYPES}. The file it names is of another type.");

        var question = ToolArgumentReader.ReadOptionalLine(arguments, QUESTION_ARGUMENT, MAX_QUESTION_CHARACTERS, "for a general description");
        return new ReadImageRequest(file, question ?? string.Empty);
    }

    /// <summary>
    /// Whether the app settings let the AI get images.
    /// </summary>
    /// <remarks>
    /// Even where the model of the chat gets attached images themselves, this tool describes them: not every provider takes
    /// an image in the result of a tool, and nobody looked at an image which the model chose.
    /// </remarks>
    private bool AreImagesAllowed => settingsManager.ConfigurationData.App.ImageInputMode is not ImageInputMode.DISABLED;

    /// <summary>
    /// What the describing model has to meet: everything the chat demands, since the question comes from it, the minimum
    /// of the collection, and what the data sources which hold the image demand.
    /// </summary>
    /// <param name="chatThread">The chat.</param>
    /// <param name="minimumConfidence">The provider confidence the collection needs.</param>
    /// <param name="dataSources">What the data sources which hold the image demand.</param>
    private static ChatRestrictions RestrictionsOf(ChatThread chatThread, ConfidenceLevel minimumConfidence, DataSourceRequirements dataSources) => chatThread.CaptureRestrictions()
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = minimumConfidence })
        .StricterOf(ChatRestrictions.NONE with { ProviderConfidence = dataSources.Confidence, DataSecurity = dataSources.Security });

    /// <summary>
    /// Keeps as much of a description and an answer as the setting allows and as fits into the room left in the context window.
    /// </summary>
    /// <remarks>
    /// Counted is the whole result as the model gets it. Each attempt takes away what the last count says is too much, a
    /// little more, see ReadFileTool.
    /// </remarks>
    /// <exception cref="ToolExecutionBlockedException">Not enough of the description fits.</exception>
    private async Task<KeptImageDescription> FitIntoRoomAsync(ToolExecutionContext context, string shownPath, DescribedImage image, string answer, int maxCharacters, int? roomTokens, CancellationToken token)
    {
        var kept = ImageDescriptionText.KeepWithin(image, answer, maxCharacters);
        if (roomTokens is not { } room)
            return kept;

        for (var attempt = 0; attempt < MAX_FITTING_ATTEMPTS; attempt++)
        {
            var content = DescribeResult(shownPath, kept).ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS);
            var tokens = await contextWindowRoom.CountAsync(context, content, token);

            // Without a count, a token is taken to hold one character, as Read File does:
            if ((tokens ?? content.Length) <= room)
                return kept;

            var fitting = tokens is { } counted ? content.Length * (long)room * FITTING_PERCENT / (100L * counted) : room;
            var target = kept.CharacterCount - (content.Length - fitting);
            if (target < LEAST_CHARACTERS_OF_A_DESCRIPTION)
                throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());

            kept = ImageDescriptionText.KeepWithin(image, answer, (int)target);
        }

        logger.LogWarning("The description of an image did not fit into the context window after {Attempts} attempts to cut it. ToolCallId={ToolCallId}, RoomTokens={RoomTokens}", MAX_FITTING_ATTEMPTS, context.ToolCallId, room);
        throw new ToolExecutionBlockedException(FilesToolReading.NoRoomMessage());
    }

    /// <summary>
    /// Writes the result for the model.
    /// </summary>
    /// <param name="shownPath">The path of the image as the model may read it.</param>
    /// <param name="kept">The description and the answer.</param>
    private static JsonObject DescribeResult(string shownPath, KeptImageDescription kept)
    {
        var objects = new JsonArray();
        foreach (var entry in kept.Image.Objects)
        {
            var description = new JsonObject { ["name"] = entry.Name };
            if (entry.Count.Length > 0)
                description["count"] = entry.Count;

            if (entry.Details.Length > 0)
                description["details"] = entry.Details;

            objects.Add(description);
        }

        var result = new JsonObject
        {
            [PATH_ARGUMENT] = shownPath,
            ["description"] = kept.Image.Description,
            ["objects"] = objects,
            ["text"] = kept.Image.Text
        };

        if (kept.Answer.Length > 0)
            result["answer"] = kept.Answer;

        if (kept.Issues.Count > 0)
            result["issues"] = new JsonArray([..kept.Issues.Select(issue => JsonValue.Create(issue))]);

        return result;
    }

    /// <summary>
    /// Why an image could not be described, for the model.
    /// </summary>
    /// <param name="outcome">The outcome without a description.</param>
    private static Exception FailureOf(ImageDescriptionOutcome outcome) => outcome.Issue switch
    {
        ImageDescriptionIssue.NO_PROVIDER => new ToolExecutionBlockedException(TB("None of the configured AI models reads images and may see this one, so AI Studio did not read it.")),
        ImageDescriptionIssue.IMAGE_NOT_PREPARED => new FileUnreadableException(outcome.ImageError switch
        {
            ModelImageErrorCode.FILE_NOT_FOUND => "The image was gone by the time it was to be read.",
            ModelImageErrorCode.FILE_NOT_READABLE => "The image cannot be read, e.g., for lack of permission.",
            ModelImageErrorCode.UNSUPPORTED_FORMAT => "The tool cannot read images of this type.",
            ModelImageErrorCode.CONTENT_MISMATCH or ModelImageErrorCode.NOT_DECODABLE => "The image is damaged, or its content does not match its type, so it cannot be read.",
            ModelImageErrorCode.TOO_MANY_PIXELS or ModelImageErrorCode.BUDGET_NOT_REACHABLE => "The image is too large to be read.",
            _ => "The image could not be read."
        }),
        ImageDescriptionIssue.NO_USABLE_ANSWER => new FileUnreadableException("The AI model which looked at the image gave no usable answer to the question about it."),
        _ => new FileUnreadableException("The AI model which looked at the image gave no usable description of it.")
    };
}