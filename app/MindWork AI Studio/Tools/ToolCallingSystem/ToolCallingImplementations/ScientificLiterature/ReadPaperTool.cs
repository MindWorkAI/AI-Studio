using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Reads the full text of a scientific paper, part by part.
/// </summary>
/// <remarks>
/// An abstract leaves out how a result came about and where it holds. So the model reads the paper itself: it gets the text
/// with its sections and formulas, reads on where the last part ended, or looks for phrases in the whole paper.<br/><br/>
///
/// The database learns which paper is read, as it learns the words of a search. So the tool needs the same trust as
/// SearchLiteratureTool, and a chat which holds internal content offers both or none. The user need not confirm a paper whose
/// address they wrote, or which a search returned, since such a request carries nothing out that was not there before.
/// </remarks>
/// <param name="databases">The databases and the settings of the tools.</param>
/// <param name="library">Gets the papers.</param>
/// <param name="settingsManager">Tells whether the preview feature is switched on.</param>
/// <param name="toolSettingsService">Reads the settings for documents.</param>
/// <param name="rustService">Reads the files of the papers.</param>
/// <param name="contextWindowRoom">Measures how much fits into the context window of the model.</param>
/// <param name="documentAttacher">Keeps a whole paper in its chat, when the settings want it.</param>
/// <param name="guardService">Filters what the databases return.</param>
/// <param name="logger">The logger.</param>
internal sealed class ReadPaperTool(ScholarlyDatabases databases, PaperLibrary library, SettingsManager settingsManager, ToolSettingsService toolSettingsService, RustService rustService, ContextWindowRoom contextWindowRoom, WebDocumentAttacher documentAttacher, PromptInjectionGuardService guardService, ILogger<ReadPaperTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ReadPaperTool).Namespace, nameof(ReadPaperTool));

    private readonly PaperReading reading = new(rustService, contextWindowRoom, documentAttacher, guardService, logger);

    /// <summary>
    /// When to use the tool, which the model has to know even before it loaded the tool. Otherwise, it takes the link to a
    /// paper for a web page.
    /// </summary>
    private const string USAGE_RULE = "Read scientific papers from databases such as arXiv with `read_paper`, also when the user gives you the web address of a paper or the link to its PDF file.";

    public string ImplementationKey => ToolSelectionRules.READ_PAPER_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.READ_PAPER_TOOL_ID,
        ImplementationKey = ToolSelectionRules.READ_PAPER_TOOL_ID,

        // No minimum confidence of its own: the collection states it, see ScientificLiteratureToolCollection.
        SettingsOwnerId = ScholarlyDatabases.OWNER_ID,
        SettingsSchema = databases.AddSettings(ToolSettingsSchemaBuilder.Create()).Build(),
        RuleBeforeLoading = USAGE_RULE,
        SystemPromptInstructions = $"""
                                    {USAGE_RULE}
                                    - Read a paper before you say anything about it which its abstract does not tell, such as its methods, its numbers, or its limits.
                                    - A call returns one part. Read on with the arguments in `next`, or start at a section with its `from` in `outline`. To find a passage in a long paper, pass `phrases`.
                                    - Usually, you read the web version of a paper, which has sections but no pages. When the user gives you the address of a PDF file, or asks for the pages of the paper, pass the address of its PDF file as `id`.
                                    - `text_from` tells in which form you read the paper. Never tell the user that you read the PDF file when it names the web version.
                                    - Tell the user where a statement stands: the section, or the page of a PDF file. The lines only serve you to go on reading, so never name them.
                                    """,
        Function = new()
        {
            Name = ToolSelectionRules.READ_PAPER_TOOL_ID,
            DescriptionForLLM = "Read the full text of a scientific paper, by the ID which search_literature returned or by its web address at arXiv, also by that of its PDF file. Returns a part of the text with its formulas, the outline of the paper, its license, and where to read on, or finds phrases in the paper.",
            Parameters = ReadPaperArguments.BuildSchema(),
        },
    };

    public string Icon => AppIcons.READ_PAPER;

    public bool IsAvailable => PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027.IsEnabled(settingsManager);

    // Whoever uploads a paper writes its text:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    public ToolOutboundData OutboundData => ToolOutboundData.THIRD_PARTY_QUERIES;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public bool IsCallExemptFromApproval(JsonElement arguments, ChatThread chatThread)
    {
        try
        {
            return ReadPaperArguments.ReadPaper(arguments, databases).SharedAddresses.Any(chatThread.IsWebAddressGivenToTheModel);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public string GetDisplayName() => TB("Read Paper");

    public string GetDescription() => TB("Reads the full text of scientific papers from databases such as arXiv.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => databases.GetLabel(fieldName);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => databases.GetDescription(fieldName);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => databases.GetDefaultValue(fieldName);

    public string GetSettingsGroupLabel(string groupKey) => databases.GetGroupLabel(groupKey);

    public IReadOnlyList<ToolSettingsGroupLink> GetSettingsGroupLinks(string groupKey) => databases.GetGroupLinks(groupKey);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(databases.Validate(settingsValues));

    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = this.ReadRequest(arguments, context.SettingsValues);
        var database = ToolCallValue.Of(request.Paper.Provider.Name);
        var address = ToolCallValue.OfAddress(request.Paper.WantsDocument ? request.Paper.Provider.GetDocumentAddress(request.Paper.Id) : request.Paper.Address);

        List<ToolCallSentence> sentences =
        [
            request.Phrases.Count > 0
                ? new(TB("The AI wants to search a paper from {0}, {1}, for: {2}."), [database, address, ToolCallValue.List(request.Phrases)])
                : new(TB("The AI wants to read a paper from {0}: {1}."), [database, address]),
        ];

        if (!request.StartsAtTheBeginning)
            sentences.Add(new(TB("It does not start at the beginning of the paper, but at a later place.")));

        return ValueTask.FromResult<ToolCallDescription?>(new ToolCallDescription(sentences));
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = this.ReadRequest(arguments, context.SettingsValues);

        //
        // The text of a paper which a message of the chat holds goes out with that message, with every request. Without a
        // version, nobody knows yet whether that is the latest one:
        //
        if (request.Paper.NamesVersion && FindAttachedPaper(context.ChatThread, request.Paper.Address, !request.Paper.WantsDocument) is { } attachedPaper)
            return this.PointToAttachedPaper(context, request, request.Paper.Id, request.Paper.Address, attachedPaper);

        var room = await contextWindowRoom.MeasureAsync(context, token);
        if (room.Tokens < FilePartReader.LEAST_ROOM_TOKENS)
            throw new ToolExecutionBlockedException(NoRoomMessage());

        var documents = await ReadWebPageTool.ReadStoredDocumentSettingsAsync(toolSettingsService);
        logger.LogInformation("Starting to read a paper. ToolCallId={ToolCallId}, Database={Database}, DocumentAccess={DocumentAccess}, WantsDocument={WantsDocument}, StartsAtTheBeginning={StartsAtTheBeginning}, PhraseCount={PhraseCount}", context.ToolCallId, request.Paper.Provider.Name, documents.Access, request.Paper.WantsDocument, request.StartsAtTheBeginning, request.Phrases.Count);

        var paper = await library.LoadAsync(request.Paper, documents, context.ReportProgress, token) ?? throw new ArgumentException($"{request.Paper.Provider.Name} has no paper with the ID '{request.Paper.Id}'.");
        if (FindAttachedPaper(context.ChatThread, paper.Publication.Address, !request.Paper.WantsDocument || paper.FilePath is null || PaperLibrary.IsMarkdown(paper.FilePath)) is { } attachedLatestPaper)
            return this.PointToAttachedPaper(context, request, paper.Publication.Id, paper.Publication.Address, attachedLatestPaper);

        return await this.reading.ReadAsync(context, request, paper, room, ScholarlyDatabases.AttachesPapers(context.SettingsValues), token) ?? throw new ToolExecutionBlockedException(NoRoomMessage());
    }

    /// <summary>
    /// Reads what the model wants, and refuses a paper of a database which is switched off.
    /// </summary>
    private ReadPaperRequest ReadRequest(JsonElement arguments, IReadOnlyDictionary<string, string> settingsValues)
    {
        var request = ReadPaperArguments.Read(arguments, databases);
        return ScholarlyDatabases.IsEnabled(request.Paper.Provider, settingsValues)
            ? request
            : throw new ToolExecutionBlockedException(string.Format(TB("The settings do not allow using {0}."), request.Paper.Provider.Name));
    }

    /// <summary>
    /// Finds a paper which a message of the chat holds already.
    /// </summary>
    /// <param name="chatThread">The chat.</param>
    /// <param name="address">The address of the paper.</param>
    /// <param name="isMarkdownEnough">Whether the text which AI Studio converted from a web page will do, although it has no pages.</param>
    private static ManagedWebDocumentAttachment? FindAttachedPaper(ChatThread chatThread, string address, bool isMarkdownEnough) =>
        chatThread.FindLoadedWebDocument(new(address)) is { } paper && (isMarkdownEnough || !PaperLibrary.IsMarkdown(paper.FilePath)) ? paper : null;

    /// <summary>
    /// The result for a paper which a message of the chat holds already. Its title was filtered when it was attached.
    /// </summary>
    private ToolExecutionResult PointToAttachedPaper(ToolExecutionContext context, ReadPaperRequest request, string id, string address, ManagedWebDocumentAttachment attachedPaper)
    {
        logger.LogInformation("The chat holds this paper already, so it is not read again. ToolCallId={ToolCallId}", context.ToolCallId);
        var description = new JsonObject
        {
            [PublicationJson.ID_FIELD] = id,
            ["title"] = attachedPaper.Title,
            ["url"] = address,
            ["file_name"] = attachedPaper.FileName,
            [PaperReading.ATTACHED_FIELD] = true,
            ["note"] = "The whole text of this paper is attached to a message of the user in this conversation, as the file named here, so AI Studio did not read it again. Use the text there.",
        };

        if (PaperReading.DescribeForm(attachedPaper.FilePath, request.Paper.WantsDocument) is { } form)
            description[PaperReading.FORM_FIELD] = form;

        return new()
        {
            JsonContent = description,
            Sources = [new Source(attachedPaper.Title, address, SourceOrigin.TOOL)],
        };
    }

    private static string NoRoomMessage() => TB("The context window of the current AI model is nearly full, so AI Studio did not read the paper. A new chat has room for it.");
}