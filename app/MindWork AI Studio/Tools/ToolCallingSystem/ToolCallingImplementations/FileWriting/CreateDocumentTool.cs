using System.Text.Json;

using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.OpenXml;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Creates a Word document or an OpenDocument text from a text the model wrote in Markdown.
/// </summary>
/// <remarks>
/// The document comes about as in the export of an answer, see DocumentWriter, but without a dialog: what the export asks
/// or tells the user, the model learns from the result. It is finished in the temporary folder of AI Studio first. Only
/// then its size is known, and FileWriter streams it to its place, so the file there is complete or stays as it was. How
/// firmly the user confirms a call is the same as for every tool which writes files, see WriteFileTool.
/// </remarks>
public sealed class CreateDocumentTool(ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, AIGeneratedContentDisclosureService disclosureService, RustService rustService, ILogger<CreateDocumentTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CreateDocumentTool).Namespace, nameof(CreateDocumentTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(CreateDocumentTool).Namespace, nameof(CreateDocumentTool));

    private const string CONTENT_ARGUMENT = "content";

    private const int BUFFER_SIZE = 64 * 1024;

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
        Function = new()
        {
            Name = ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID,
            DescriptionForLLM = "Create a Word document (.docx) or an OpenDocument text (.odt) on the computer of the user from a text in Markdown, e.g., a letter, a report, or minutes. It can also replace an existing document. Missing subfolders are created. Returns the path and the size of the document.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredString(FileWritingToolCalls.PATH_ARGUMENT, "The path of the document: the label of a folder listed in the description of this tool, followed by the path inside that folder, with / between the names and with the extension .docx or .odt, e.g., Reports/2026/Summary.docx for the folder Reports.")
                .RequiredString(CONTENT_ARGUMENT, "The text of the document as Markdown: headings, lists, tables, quotes, code blocks, links, and formulas in LaTeX between dollar signs.")
                .OptionalEnum(FileWritingToolCalls.IF_EXISTS_ARGUMENT, $"Optional: what to do when the file exists. {FileWritingToolCalls.REFUSE}, the default, leaves it as it is and reports an error; {FileWritingToolCalls.OVERWRITE} replaces it as a whole, which cannot be undone.", FileWritingToolCalls.WHOLE_FILE_VALUES)
                .Build(),
        },
    };

    /// <summary>
    /// Offers exactly the folders this chat may write into.
    /// </summary>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return FileWritingToolCalls.DescribeFolders(definition.Function, access.Roots);
    }

    public string Icon => AppIcons.CREATE_DOCUMENT;

    // The result holds only what the model wrote itself, and the size of the document:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    // The document stays on this computer:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // A file on the computer of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows the path, which the user confirmed:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public IReadOnlySet<string> ContentTraceArgumentNames { get; } = new HashSet<string>(StringComparer.Ordinal) { CONTENT_ARGUMENT };

    public string GetDisplayName() => TB("Create Document");

    public string GetDescription() => TA("Lets the AI save a text as a Word document or an OpenDocument text on your computer, e.g., a letter or a report. You confirm every new document and, each time, that one replaces an existing file.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDefaultValue(fieldName, defaultWriteFolder);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FileWritingSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    public async ValueTask<ToolApprovalRequirement> GetCallApprovalRequirementAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return Plan(ReadRequest(arguments), access).Requirement;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        try
        {
            return new(FileWritingToolCalls.DescribeWithoutSize(Plan(request, access)));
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
        if (FormatOf(request.Path) is FileExportFormat.NONE)
            return null;

        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return FileWritingToolCalls.OfferOtherFolder(arguments.GetRawText(), request.Path, access);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);

        // Whether the file may be written at all shows before the document comes about, which takes a while:
        var target = Plan(request, access).Target;
        var format = FormatOf(request.Path);
        using var document = await this.CreateAsync(request, format, target, token);
        var bytes = new FileInfo(document.FilePath).Length;
        var outcome = await FileWriter.WriteAsync(access, target, request.Mode, context.ConfirmedRequirement, bytes, async (_, stream, writeToken) =>
        {
            await using var file = new FileStream(document.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await file.CopyToAsync(stream, BUFFER_SIZE, writeToken);
        }, logger, token);

        logger.LogInformation("Created a document for the AI. ToolCallId={ToolCallId}, Format={Format}, Action={Action}, Bytes={Bytes}", context.ToolCallId, format, outcome.Plan.Action, outcome.File.SizeBytes);
        var result = FileWritingToolCalls.DescribeResult(outcome);
        result["format"] = format.FileExtension.TrimStart('.');
        return new ToolExecutionResult
        {
            JsonContent = result,
            WrittenFiles = [outcome.File],
        };
    }

    /// <summary>
    /// Reads the document the model asked to create.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <exception cref="ArgumentException">An argument is missing or wrong.</exception>
    internal static CreateDocumentRequest ReadRequest(JsonElement arguments)
    {
        var path = FileWritingAccess.ReadPath(arguments, FileWritingToolCalls.PATH_ARGUMENT);
        var content = ToolArgumentReader.ReadRequiredText(arguments, CONTENT_ARGUMENT);
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException($"Argument '{CONTENT_ARGUMENT}' is empty, so the document would hold nothing.");

        return new(path, content, FileWritingToolCalls.ReadWholeFileMode(arguments));
    }

    /// <summary>
    /// Finds out what a call would do right now. How large the document becomes shows only once it came about.
    /// </summary>
    /// <param name="request">The document, as ReadRequest read it.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <exception cref="ToolExecutionBlockedException">The tool refuses the call.</exception>
    internal static FileWritePlan Plan(CreateDocumentRequest request, FileWritingAccess access)
    {
        // First, since no folder would help such a file:
        var format = FormatOf(request.Path);
        if (format is FileExportFormat.NONE)
            throw FileWritingRefusals.NoDocumentFormat(request.Path);

        // A link may lead to a file of another type, which would then hold a document:
        var target = access.ResolveTarget(request.Path);
        return FormatOf(target.PhysicalPath) == format
            ? access.Plan(target, request.Mode, bytes: null)
            : throw FileWritingRefusals.NoDocumentFormat(target.DisplayPath);
    }

    /// <summary>
    /// The format a file has by its name; NONE for one which the tool does not write.
    /// </summary>
    private static FileExportFormat FormatOf(string path) => FORMATS.FirstOrDefault(format => string.Equals(Path.GetExtension(path), format.FileExtension, StringComparison.OrdinalIgnoreCase), FileExportFormat.NONE);

    /// <summary>
    /// Writes the document into the temporary folder of AI Studio.
    /// </summary>
    /// <param name="request">The document, as ReadRequest read it.</param>
    /// <param name="format">Its format.</param>
    /// <param name="target">The file it is meant for, by which the messages name it.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>The finished document. Disposing it removes the file.</returns>
    /// <exception cref="ToolExecutionBlockedException">No document came about.</exception>
    private async Task<StagedDocument> CreateAsync(CreateDocumentRequest request, FileExportFormat format, FileWriteTarget target, CancellationToken token)
    {
        // Without a message to the user, who sees the refusal of the call:
        if (!(await Pandoc.CheckAvailabilityAsync(rustService, showMessages: false, showSuccessMessage: false)).IsAvailable)
            throw FileWritingRefusals.PandocMissing(target);

        StagedDocument? document = null;
        try
        {
            document = StagedDocument.Create(format.FileExtension, logger);
            var result = await DocumentWriter.WriteAsync(new DocumentWriteRequest(request.Content, disclosureService.DisclosureOf(request.Content), format, document.FilePath), rustService, logger, token);

            // Pandoc reports the cancellation as a failure:
            token.ThrowIfCancellationRequested();
            if (result.Outcome is not DocumentWriteOutcome.WRITTEN || !File.Exists(document.FilePath))
                throw FileWritingRefusals.NotCreated(target);

            return document;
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