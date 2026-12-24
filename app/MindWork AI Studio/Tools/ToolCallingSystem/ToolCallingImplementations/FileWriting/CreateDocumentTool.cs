using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.OpenXml;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Creates a Word document or an OpenDocument text from a text the model wrote in Markdown, also from a document template.
/// </summary>
/// <remarks>
/// The document comes about as in the export of an answer, see DocumentWriter, but without a dialog: what the export asks
/// or tells the user, the model learns from the result. It is finished in the temporary folder of AI Studio first. Only
/// then its size is known, and FileWriter streams it to its place, so the file there is complete or stays as it was. How
/// firmly the user confirms a call is the same as for every tool which writes files, see WriteFileTool.<br/><br/>
///
/// The function knows about document templates only when the settings hold one which it can fill. The model then learns
/// their names from its description, and their placeholders from Describe Document Template, see DocumentDrafter.
/// </remarks>
public sealed class CreateDocumentTool(SettingsManager settingsManager, ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, AIGeneratedContentDisclosureService disclosureService, DocumentTemplateFillingService fillingService, PromptInjectionGuardService guardService, RustService rustService, ILogger<CreateDocumentTool> logger) : IToolImplementation
{
    private readonly DocumentTemplateAITask aiTask = new(fillingService, guardService, settingsManager);

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CreateDocumentTool).Namespace, nameof(CreateDocumentTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(CreateDocumentTool).Namespace, nameof(CreateDocumentTool));

    /// <summary>
    /// The argument with the text of the document, named like the placeholder which takes it in a template.
    /// </summary>
    internal const string CONTENT_ARGUMENT = "content";

    /// <summary>
    /// The argument with the values of the placeholders outside of the rows.
    /// </summary>
    internal const string PLACEHOLDERS_ARGUMENT = "placeholders";

    /// <summary>
    /// The argument with the rows of tables which repeat for each entry.
    /// </summary>
    internal const string ROWS_ARGUMENT = "rows";

    private const string WITHOUT_VALUES = "when the call fills no placeholder of a document template";

    private const int BUFFER_SIZE = 64 * 1024;

    /// <summary>
    /// What the instructions add once there is a template to fill.
    /// </summary>
    private const string TEMPLATE_INSTRUCTIONS =
        """
        - Name a document template in `template` when the user asks for one, or when its name shows that it is made for this document. The document is then always a Word document (`.docx`).
        - A prepared template takes `content` where its placeholder `content` stands. Fill the other placeholders through `placeholders`, and the rows of its tables through `rows`. When it has no placeholder `content`, pass an empty text there.
        - For any other template, pass the whole text in `content` and nothing else. Another AI model then decides what goes where in the template, so state every fact which the template asks for in the text, e.g., the date or the recipient.
        - Do not repeat in `content` what another placeholder shows, e.g., the title or the date.
        - Never make a value up. Leave out a placeholder whose value you do not know, and tell the user which ones are missing.
        - When the result lists `issues`, tell the user about those which matter for the document.
        """;

    /// <summary>
    /// The formats the tool writes. A LaTeX document is a plain text, which the model writes itself with Write File.
    /// </summary>
    private static readonly FileExportFormat[] FORMATS = [FileExportFormat.MICROSOFT_WORD, FileExportFormat.OPEN_DOCUMENT_TEXT];

    public string ImplementationKey => ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID,
        ImplementationKey = ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, see FindFilesTool:
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT],
        },

        // The minimum provider confidence is that of the collection, see FileWritingToolCollection:
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FileWritingSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),
        SystemPromptInstructions = """
                                   Use `create_document` to save a text as a Word document (`.docx`) or an OpenDocument text (`.odt`), e.g., a letter, a report, or minutes. The extension in `path` decides which of them it becomes. When the user names neither, choose `.docx`.
                                   - Pass the whole text of the document in `content` as Markdown, without a code fence around it. Its headings, lists, tables, and formulas become those of the document.
                                   - Write only what belongs into the document, without words to the user such as "Here is your letter:".
                                   - A document is always written as a whole: the tool can neither add to an existing one nor change a part of it.
                                   """,
        Function = CreateFunction(templates: []),
    };

    /// <summary>
    /// Describes the function, with the document templates it can fill.
    /// </summary>
    /// <param name="templates">The templates; without any, the function says nothing about them.</param>
    private static ToolFunctionDefinition CreateFunction(IReadOnlyList<NamedDocumentTemplate> templates)
    {
        var parameters = ToolParameterSchemaBuilder.Create()
            .RequiredString(FileWritingToolCalls.PATH_ARGUMENT, "The path of the document: the label of a folder listed in the description of this tool, followed by the path inside that folder, with / between the names and with the extension .docx or .odt, e.g., Reports/2026/Summary.docx for the folder Reports.")
            .RequiredString(CONTENT_ARGUMENT, "The text of the document as Markdown: headings, lists, tables, quotes, code blocks, links, and formulas in LaTeX between dollar signs.");

        if (templates.Count > 0)
        {
            var valueSchema = NamedArgumentValue.EntrySchema(
                "The name of the placeholder, e.g., meeting.date.",
                "The value, in the form its type asks for: one line of text, several lines, one entry per line for a list, a date such as 2026-09-01, a time such as 14:30, a number, or Markdown for the type content.");

            parameters
                .OptionalString(FillableDocumentTemplates.TEMPLATE_ARGUMENT, "Optional: the name of a document template, exactly as the description of this tool lists it. Only for .docx.")
                .OptionalObjectArray(PLACEHOLDERS_ARGUMENT, "Optional, only for a prepared template: the values of its placeholders, except for content and for those of its rows.", valueSchema)
                .OptionalObjectArray(ROWS_ARGUMENT, "Optional, only for a prepared template: the rows of its tables which repeat for each entry, in their order, e.g., one for each agenda item.", NamedArgumentValue.GroupSchema("The placeholders of the row, all of the same kind of entry, e.g., agendaItem.title and agendaItem.content.", valueSchema));
        }

        parameters.OptionalEnum(FileWritingToolCalls.IF_EXISTS_ARGUMENT, $"Optional: what to do when the file exists. {FileWritingToolCalls.REFUSE}, the default, leaves it as it is and reports an error; {FileWritingToolCalls.OVERWRITE} replaces it as a whole, which cannot be undone.", FileWritingToolCalls.WHOLE_FILE_VALUES);
        return new()
        {
            Name = ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID,
            DescriptionForLLM = DescribeTemplates("Create a Word document (.docx) or an OpenDocument text (.odt) on the computer of the user from a text in Markdown, e.g., a letter, a report, or minutes. It can also replace an existing document. Missing subfolders are created. Returns the path and the size of the document.", templates),
            Parameters = parameters.Build(),
        };
    }

    /// <summary>
    /// Adds the names of the templates to the description of the function.
    /// </summary>
    private static string DescribeTemplates(string description, IReadOnlyList<NamedDocumentTemplate> templates)
    {
        if (templates.Count == 0)
            return description;

        var text = new StringBuilder(description);
        text.AppendLineLF();
        text.AppendLineLF();
        text.AppendLineLF($"The document templates of the user, by the name which {FillableDocumentTemplates.TEMPLATE_ARGUMENT} takes. A document from one of them gets its look, e.g., its fonts, its header, and its footer:");
        foreach (var template in templates)
            text.AppendLineLF($"- {template.Name}");

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Offers exactly the folders this chat may write into, and the document templates there are.
    /// </summary>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return FileWritingToolCalls.DescribeFolders(CreateFunction(FillableDocumentTemplates.Of(settingsManager)), access.Roots);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Says nothing about document templates while there is none to fill.
    /// </remarks>
    public ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(FillableDocumentTemplates.Of(settingsManager).Count > 0 ? $"{definition.SystemPromptInstructions}\n{TEMPLATE_INSTRUCTIONS}" : definition.SystemPromptInstructions);

    public string Icon => AppIcons.CREATE_DOCUMENT;

    // The result holds only what the model wrote itself, and the size of the document:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    // The document stays on this computer, but the text may go to the model which the settings choose for filling a template, see DocumentTemplateAITask:
    public ToolOutboundData OutboundData => ToolOutboundData.CONFIGURED_SERVICE;

    // A file on the computer of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows the path, which the user confirmed:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public IReadOnlySet<string> ContentTraceArgumentNames { get; } = new HashSet<string>(StringComparer.Ordinal) { CONTENT_ARGUMENT, PLACEHOLDERS_ARGUMENT, ROWS_ARGUMENT };

    public string GetDisplayName() => TB("Create Document");

    public string GetDescription() => TA("Lets the AI save a text as a Word document or an OpenDocument text on your computer, e.g., a letter or a report, also with your document templates. You confirm every new document and, each time, that one replaces an existing file.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDefaultValue(fieldName, defaultWriteFolder);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FileWritingSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    public async ValueTask<ToolApprovalRequirement> GetCallApprovalRequirementAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        var request = ReadRequest(arguments);
        return Plan(request, this.FindTemplate(request), access).Requirement;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var template = this.FindTemplate(request);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        try
        {
            var sentences = FileWritingToolCalls.DescribeWithoutSize(Plan(request, template, access));
            if (template is null)
                return new(sentences);

            sentences.Add(new(TB("The file gets its look from the document template '{0}'."), [ToolCallValue.Of(template.Name)]));
            if (!await this.IsPreparedAsync(request, template, token))
                sentences.AddRange(this.aiTask.Describe(context.ChatThread, context.Provider));

            return new(sentences);
        }
        catch (ToolExecutionBlockedException exception) when (exception.ErrorCode is FileWritingErrorCodes.EXISTS)
        {
            return new([FileWritingToolCalls.DescribeExisting(access.ResolveTarget(request.Path))]);
        }
    }

    /// <inheritdoc />
    public async ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);

        // Such a file is refused in every folder:
        var format = FormatOf(request.Path);
        if (format is FileExportFormat.NONE || (request.Template is not null && format is not FileExportFormat.MICROSOFT_WORD))
            return null;

        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return FileWritingToolCalls.OfferOtherFolder(arguments.GetRawText(), request.Path, access);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);

        // Whether the file may be written at all shows before the document comes about, which takes a while:
        var template = this.FindTemplate(request);
        var target = Plan(request, template, access).Target;
        var format = FormatOf(request.Path);
        using var document = await this.CreateAsync(request, template, format, target, context, token);
        var bytes = new FileInfo(document.FilePath).Length;
        var outcome = await FileWriter.WriteAsync(access, target, request.Mode, context.ConfirmedRequirement, bytes, async (_, stream, writeToken) =>
        {
            await using var file = new FileStream(document.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await file.CopyToAsync(stream, BUFFER_SIZE, writeToken);
        }, logger, token);

        logger.LogInformation("Created a document for the AI. ToolCallId={ToolCallId}, Format={Format}, HasTemplate={HasTemplate}, Action={Action}, Bytes={Bytes}, IssueCount={IssueCount}", context.ToolCallId, format, template is not null, outcome.Plan.Action, outcome.File.SizeBytes, document.Issues.Count);
        var result = FileWritingToolCalls.DescribeResult(outcome);
        result["format"] = format.FileExtension.TrimStart('.');
        if (template is not null)
            result[FillableDocumentTemplates.TEMPLATE_ARGUMENT] = template.Name;

        if (document.Issues.Count > 0)
            result["issues"] = new JsonArray([..document.Issues.Select(issue => JsonValue.Create(issue))]);

        return new ToolExecutionResult
        {
            JsonContent = result,
            WrittenFiles = [outcome.File],

            // The issues quote the text of the document, and the model which wrote it must not vouch for an address in it:
            WebAddressesCountAsGiven = false,
        };
    }

    /// <summary>
    /// Reads the document the model asked to create.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <exception cref="ArgumentException">An argument is missing or wrong.</exception>
    /// <exception cref="ToolExecutionBlockedException">The call names a document template, but nothing which goes into it.</exception>
    internal static CreateDocumentRequest ReadRequest(JsonElement arguments)
    {
        var path = FileWritingAccess.ReadPath(arguments, FileWritingToolCalls.PATH_ARGUMENT);
        var content = ToolArgumentReader.ReadRequiredText(arguments, CONTENT_ARGUMENT);
        var template = ReadTemplate(arguments);
        if (string.IsNullOrWhiteSpace(content) && template is null)
            throw new ArgumentException($"Argument '{CONTENT_ARGUMENT}' is empty, so the document would hold nothing.");

        if (string.IsNullOrWhiteSpace(content) && template!.Values.All(string.IsNullOrWhiteSpace))
            throw DocumentTemplateRefusals.NothingToFill(template.Name);

        return new(path, content, FileWritingToolCalls.ReadWholeFileMode(arguments), template);
    }

    private static DocumentTemplateInput? ReadTemplate(JsonElement arguments)
    {
        var name = ToolArgumentReader.ReadOptionalString(arguments, FillableDocumentTemplates.TEMPLATE_ARGUMENT, "to create the document without a template");
        var placeholders = ToolArgumentReader.ReadOptionalNamedValues(arguments, PLACEHOLDERS_ARGUMENT, WITHOUT_VALUES);
        var rows = ToolArgumentReader.ReadOptionalNamedValueGroups(arguments, ROWS_ARGUMENT, WITHOUT_VALUES);
        if (!string.IsNullOrEmpty(name))
            return new(name, placeholders, rows);

        // An empty name is no name, but it may be the way of a model to say that there is none:
        return placeholders.Count == 0 && rows.Count == 0
            ? null
            : throw new ArgumentException($"The call passes values in '{PLACEHOLDERS_ARGUMENT}' or '{ROWS_ARGUMENT}', but '{FillableDocumentTemplates.TEMPLATE_ARGUMENT}' names no document template which they could go into.");
    }

    /// <summary>
    /// Finds the document template which the model named; null when it named none.
    /// </summary>
    /// <exception cref="ToolExecutionBlockedException">There is no template of this name.</exception>
    private NamedDocumentTemplate? FindTemplate(CreateDocumentRequest request) => request.Template is { } input ? FillableDocumentTemplates.Get(FillableDocumentTemplates.Of(settingsManager), input.Name) : null;

    /// <summary>
    /// Finds out what a call would do right now. How large the document becomes shows only once it came about.
    /// </summary>
    /// <param name="request">The document, as ReadRequest read it.</param>
    /// <param name="template">Its document template; null without one.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <exception cref="ToolExecutionBlockedException">The tool refuses the call.</exception>
    private static FileWritePlan Plan(CreateDocumentRequest request, NamedDocumentTemplate? template, FileWritingAccess access)
    {
        // First, since no folder would help such a file:
        var format = CheckFormat(request, template);

        // A link may lead to a file of another type, which would then hold a document:
        var target = access.ResolveTarget(request.Path);
        if (FormatOf(target.PhysicalPath) != format)
            throw FileWritingRefusals.NoDocumentFormat(target.DisplayPath);

        // The writer checks this as well, but only for the staged file it writes into:
        if (template is not null && WordDocumentFile.IsTheTemplate(PathTools.ResolveLinks(template.Template.FilePath), target.PhysicalPath))
            throw DocumentTemplateRefusals.IsTheTemplate(template.Name, target);

        return access.Plan(target, request.Mode, bytes: null);
    }

    /// <summary>
    /// Whether the placeholders of the template say where the text goes, so that the call fills it without another model.
    /// </summary>
    /// <exception cref="ToolExecutionBlockedException">The file cannot be read, or the call names placeholders of a template which is not prepared.</exception>
    private async Task<bool> IsPreparedAsync(CreateDocumentRequest request, NamedDocumentTemplate template, CancellationToken token)
    {
        var placeholders = await FillableDocumentTemplates.ReadAsync(template, documentTemplate => DocumentTemplatePlaceholderCheck.ReadAsync(documentTemplate, logger, token), logger);
        if (placeholders.PlacesTheContent is true)
            return true;

        return request.Template is { NamesPlaceholders: true } ? throw DocumentTemplateRefusals.NotPrepared(template.Name) : false;
    }

    /// <summary>
    /// Checks that the tool can write a document of the type the path names.
    /// </summary>
    /// <returns>The format of the document.</returns>
    /// <exception cref="ToolExecutionBlockedException">It cannot, whatever the folder.</exception>
    private static FileExportFormat CheckFormat(CreateDocumentRequest request, NamedDocumentTemplate? template)
    {
        var format = FormatOf(request.Path);
        if (format is FileExportFormat.NONE)
            throw FileWritingRefusals.NoDocumentFormat(request.Path);

        return template is null || format is FileExportFormat.MICROSOFT_WORD ? format : throw DocumentTemplateRefusals.OtherFormat(template.Name, request.Path);
    }

    /// <summary>
    /// The format a file has by its name; NONE for one which the tool does not write.
    /// </summary>
    private static FileExportFormat FormatOf(string path) => FORMATS.FirstOrDefault(format => string.Equals(Path.GetExtension(path), format.FileExtension, StringComparison.OrdinalIgnoreCase), FileExportFormat.NONE);

    /// <summary>
    /// Writes the document into the temporary folder of AI Studio.
    /// </summary>
    /// <remarks>
    /// Without a template, Pandoc writes the document. Into a template, AI Studio writes itself, and Pandoc only converts
    /// the formulas, which stay LaTeX without it, see DocumentWriter.
    /// </remarks>
    /// <param name="request">The document, as ReadRequest read it.</param>
    /// <param name="template">Its document template; null without one.</param>
    /// <param name="format">Its format.</param>
    /// <param name="target">The file it is meant for, by which the messages name it.</param>
    /// <param name="context">The call.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>The finished document. Disposing it removes the file.</returns>
    /// <exception cref="ToolExecutionBlockedException">No document came about.</exception>
    private async Task<CreatedDocument> CreateAsync(CreateDocumentRequest request, NamedDocumentTemplate? template, FileExportFormat format, FileWriteTarget target, ToolExecutionContext context, CancellationToken token)
    {
        // Without a message to the user, who sees the refusal of the call:
        if (template is null && !(await Pandoc.CheckAvailabilityAsync(rustService, showMessages: false, showSuccessMessage: false)).IsAvailable)
            throw FileWritingRefusals.PandocMissing(target);

        StagedDocument? document = null;
        try
        {
            var drafter = new DocumentDrafter(settingsManager, disclosureService, this.aiTask, logger);
            var draft = template is not null && request.Template is { } input ? await drafter.DraftAsync(request.Content, input, template, context, token) : drafter.Draft(request.Content);
            document = StagedDocument.Create(format.FileExtension, logger);
            var result = await DocumentWriter.WriteAsync(new DocumentWriteRequest(draft.Markdown, draft.Disclosure, format, document.FilePath, draft.Template), rustService, logger, token);

            // Pandoc reports the cancellation as a failure:
            token.ThrowIfCancellationRequested();

            // Without the plan of the call, the document would hold the text, but none of the values the model passed:
            if (template is not null && ((draft.IsFilledByTheCall && result.LacksItsPlan) || result.Outcome is DocumentWriteOutcome.TEMPLATE_CHANGED_MEANWHILE))
            {
                logger.LogWarning("The document template '{TemplatePath}' could not be filled for the AI: {Outcome}, {FillOutcome}.", template.Template.FilePath, result.Outcome, result.FillResult?.Outcome);
                throw DocumentTemplateRefusals.NotFilled(template.Name);
            }

            if (result.Outcome is not DocumentWriteOutcome.WRITTEN || !File.Exists(document.FilePath))
                throw FileWritingRefusals.NotCreated(target);

            return new(document, [..draft.Issues, ..CreatedDocumentIssues.Of(result, draft.Template?.Content)]);
        }
        catch (Exception exception)
        {
            document?.Dispose();
            if (exception is OperationCanceledException or ToolExecutionBlockedException)
                throw;

            // The message of the system would tell the model a full path:
            logger.LogError(exception, "Could not create the document '{FilePath}' for the AI.", target.PhysicalPath);
            throw FileWritingRefusals.NotCreated(target);
        }
    }
}