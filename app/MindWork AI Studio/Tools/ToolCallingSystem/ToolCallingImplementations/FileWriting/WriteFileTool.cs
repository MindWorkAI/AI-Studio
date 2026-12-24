using System.Buffers;
using System.Text;
using System.Text.Json;

using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Writes a text the model wrote into a file on the computer of the user, e.g., source code, Markdown, or LaTeX.
/// </summary>
/// <remarks>
/// Creating a file asks the user first, whatever the settings say, and changing one asks every single time, see
/// GetCallApprovalRequirementAsync. The model names a file by the label of its folder, as the Files tools do, and learns
/// back only that path, never a full one. How the text becomes a file is decided by its name, see TextFileFormat.
/// </remarks>
public sealed class WriteFileTool(ToolSettingsService toolSettingsService, RuntimeInfoResponse runtimeInfo, ILogger<WriteFileTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(WriteFileTool).Namespace, nameof(WriteFileTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(WriteFileTool).Namespace, nameof(WriteFileTool));

    private const string CONTENT_ARGUMENT = "content";

    private const string REFUSE = "refuse";
    private const string OVERWRITE = "overwrite";
    private const string APPEND = "append";

    private const int BUFFER_SIZE = 64 * 1024;

    private static readonly string[] IF_EXISTS_VALUES = [REFUSE, OVERWRITE, APPEND];

    public string ImplementationKey => ToolSelectionRules.WRITE_FILE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.WRITE_FILE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.WRITE_FILE_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, see FindFilesTool:
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT],
        },

        // The minimum provider confidence is that of the collection, see FileWritingToolCollection:
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FileWritingSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),
        SystemPromptInstructions = """
                                   Use `write_file` to save a plain text as a file, e.g., source code, Markdown, LaTeX, HTML, JSON, CSV, or notes. It writes no Office documents, PDF files, or images: a text inside a file named `.docx` or `.pdf` is broken.
                                   - Pass the whole text of the file in `content`, without a code fence around it.
                                   - By default, the tool never touches an existing file. When the file exists and the user did not say what to do with it, choose another name. Set `if_exists` to `overwrite` only when the user wants the existing file replaced.
                                   - For a long text, write the first part, then add the others with `if_exists` set to `append`. The text goes right behind the last character of the file, so end each part with a line break. In a CSV or TSV file, each part starts a new row.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.WRITE_FILE_TOOL_ID,
            DescriptionForLLM = "Write a plain text into a new file on the computer of the user, e.g., save source code, Markdown, LaTeX, HTML, JSON, CSV, or notes. It can also overwrite an existing text file or append to one. Missing subfolders are created. Returns the path and the size of the file.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredString(FileWritingToolCalls.PATH_ARGUMENT, "The path of the file: the label of a folder listed in the description of this tool, followed by the path inside that folder, with / between the names and with the file extension, e.g., Reports/2026/Summary.md for the folder Reports.")
                .RequiredString(CONTENT_ARGUMENT, "The text to write, exactly as it should stand in the file. It may be empty for a new file.")
                .OptionalEnum(FileWritingToolCalls.IF_EXISTS_ARGUMENT, $"Optional: what to do when the file exists. {REFUSE}, the default, leaves it as it is and reports an error; {OVERWRITE} replaces its whole content, which cannot be undone; {APPEND} adds the text to its end.", IF_EXISTS_VALUES)
                .Build(),
        },
    };

    /// <summary>
    /// Offers exactly the folders this chat may write into.
    /// </summary>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, runtimeInfo.LinuxPackageType);
        return FileWritingToolCalls.DescribeFolders(definition.Function, access.Roots);
    }

    public string Icon => AppIcons.CREATE_FILES;

    // The result holds only what the model wrote itself: the path, and the size of its text.
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    // The file stays on this computer:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // A file on the computer of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows the path, which the user confirmed:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public IReadOnlySet<string> ContentTraceArgumentNames { get; } = new HashSet<string>(StringComparer.Ordinal) { CONTENT_ARGUMENT };

    public string GetDisplayName() => TB("Write File");

    public string GetDescription() => TA("Lets the AI save a text as a file on your computer, e.g., source code, Markdown, or LaTeX. You confirm every new file and, each time, every change to an existing one.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDefaultValue(fieldName, runtimeInfo.LinuxPackageType);

    /// <inheritdoc />
    /// <remarks>
    /// The warnings concern the settings of all tools of the collection, which the settings dialog shows once, so this
    /// tool reports them for the others as well.
    /// </remarks>
    public IReadOnlyList<string> GetSettingsWarnings(IReadOnlyDictionary<string, string> settingsValues) => FileWritingSettingsFields.GetWarnings(settingsValues, runtimeInfo.LinuxPackageType);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FileWritingSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    public async ValueTask<ToolApprovalRequirement> GetCallApprovalRequirementAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, runtimeInfo.LinuxPackageType);
        return Plan(ReadRequest(arguments), access).Requirement;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, runtimeInfo.LinuxPackageType);
        return DescribeRequest(ReadRequest(arguments), access);
    }

    /// <inheritdoc />
    public async ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);

        // Such a file is refused in every folder:
        if (BinaryFiles.IsBinary(request.Path))
            return null;

        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, runtimeInfo.LinuxPackageType);
        return FileWritingToolCalls.OfferOtherFolder(arguments.GetRawText(), request.Path, access);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, runtimeInfo.LinuxPackageType);
        var outcome = await WriteAsync(request, access, context.ConfirmedRequirement, logger, token);

        logger.LogInformation("Wrote a file for the AI. ToolCallId={ToolCallId}, Action={Action}, Bytes={Bytes}", context.ToolCallId, outcome.Plan.Action, outcome.File.SizeBytes);
        return new ToolExecutionResult
        {
            JsonContent = FileWritingToolCalls.DescribeResult(outcome),
            WrittenFiles = [outcome.File],
        };
    }

    /// <summary>
    /// Reads the file the model asked to write.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <exception cref="ArgumentException">An argument is missing or wrong.</exception>
    internal static WriteFileRequest ReadRequest(JsonElement arguments)
    {
        var path = FileWritingAccess.ReadPath(arguments, FileWritingToolCalls.PATH_ARGUMENT);
        var content = ToolArgumentReader.ReadRequiredText(arguments, CONTENT_ARGUMENT);
        var mode = ToolArgumentReader.ReadOptionalChoice(arguments, FileWritingToolCalls.IF_EXISTS_ARGUMENT, IF_EXISTS_VALUES, "to leave an existing file as it is") switch
        {
            OVERWRITE => FileWriteMode.OVERWRITE,
            APPEND => FileWriteMode.APPEND,
            _ => FileWriteMode.REFUSE,
        };

        if (mode is FileWriteMode.APPEND && content.Length == 0)
            throw new ArgumentException($"Argument '{CONTENT_ARGUMENT}' is empty, so there is nothing to append.");

        return new(path, content, mode);
    }

    /// <summary>
    /// Says what a call is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The file, as ReadRequest read it.</param>
    /// <param name="access">Where the tools may write.</param>
    internal static ToolCallDescription DescribeRequest(WriteFileRequest request, FileWritingAccess access)
    {
        try
        {
            var plan = Plan(request, access);
            return new(FileWritingToolCalls.Describe(plan, CountBytes(request, plan.Target)));
        }
        catch (ToolExecutionBlockedException exception) when (exception.ErrorCode is FileWritingErrorCodes.EXISTS)
        {
            return new([FileWritingToolCalls.DescribeExisting(access.ResolveTarget(request.Path))]);
        }
    }

    /// <summary>
    /// Finds out what a call would do right now.
    /// </summary>
    /// <param name="request">The file, as ReadRequest read it.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <exception cref="ToolExecutionBlockedException">The tool refuses the call.</exception>
    internal static FileWritePlan Plan(WriteFileRequest request, FileWritingAccess access)
    {
        var target = ResolveTarget(request, access);
        return access.Plan(target, request.Mode, CountBytes(request, target));
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="request">The file, as ReadRequest read it.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="confirmedRequirement">What the user confirmed, see ToolExecutionContext.ConfirmedRequirement.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The file was not written.</exception>
    internal static async Task<FileWriteOutcome> WriteAsync(WriteFileRequest request, FileWritingAccess access, ToolApprovalRequirement confirmedRequirement, ILogger logger, CancellationToken token)
    {
        var target = ResolveTarget(request, access);
        var format = TextFileFormat.Of(target);
        return await FileWriter.WriteAsync(access, target, request.Mode, confirmedRequirement, CountBytes(request, target), async (plan, stream, writeToken) =>
        {
            var text = plan is { Action: FileWriteAction.APPEND, PreviousBytes: > 0 }
                ? format.PrepareToFollow(request.Content, await CopyExistingTextAsync(plan, format, stream, writeToken))
                : format.Prepare(request.Content);

            // The byte order mark, where the format has one, goes only to the beginning of the file:
            await using var writer = new StreamWriter(stream, format.Encoding, leaveOpen: true);
            await writer.WriteAsync(text.AsMemory(), writeToken);
        }, logger, token);
    }

    private static FileWriteTarget ResolveTarget(WriteFileRequest request, FileWritingAccess access)
    {
        // First, since no folder would help such a file:
        if (BinaryFiles.IsBinary(request.Path))
            throw FileWritingRefusals.NoTextFormat(request.Path);

        var target = access.ResolveTarget(request.Path);
        return BinaryFiles.IsBinary(target.PhysicalPath) ? throw FileWritingRefusals.NoTextFormat(target.DisplayPath) : target;
    }

    /// <summary>
    /// How many bytes the text of a call takes.
    /// </summary>
    /// <remarks>
    /// Rows added to a table may take a few bytes more: only reading the whole file tells whether they need a line break
    /// before them, see CsvTextEnd.
    /// </remarks>
    private static long CountBytes(WriteFileRequest request, FileWriteTarget target)
    {
        var format = TextFileFormat.Of(target);
        var followsText = request.Mode is FileWriteMode.APPEND && new FileInfo(target.PhysicalPath) is { Exists: true, Length: > 0 };
        return format.Encoding.GetByteCount(format.Prepare(request.Content)) + (followsText ? 0 : format.Encoding.Preamble.Length);
    }

    /// <summary>
    /// Copies the text a file holds already, piece by piece.
    /// </summary>
    /// <remarks>
    /// The bytes stay as they are, but have to be a text in UTF-8: a text in another encoding would become unreadable from
    /// where the new one begins, and anything else would break.
    /// </remarks>
    /// <param name="plan">The file.</param>
    /// <param name="format">How its text is written.</param>
    /// <param name="stream">Where the copy goes.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>How the text ends; only a table is followed to its end.</returns>
    /// <exception cref="ToolExecutionBlockedException">The file holds no such text, or changed meanwhile.</exception>
    private static async Task<CsvTextEnd> CopyExistingTextAsync(FileWritePlan plan, TextFileFormat format, Stream stream, CancellationToken token)
    {
        var end = new CsvTextEnd();
        var decoder = ByteOrderMark.STRICT_UTF8_WITHOUT_MARK.GetDecoder();
        var bytes = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
        var characters = ArrayPool<char>.Shared.Rent(Encoding.UTF8.GetMaxCharCount(BUFFER_SIZE));
        try
        {
            await using var existingFile = new FileStream(plan.Target.PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var copiedBytes = 0L;
            int count;
            do
            {
                count = await existingFile.ReadAsync(bytes.AsMemory(0, BUFFER_SIZE), token);
                var characterCount = decoder.GetChars(bytes.AsSpan(0, count), characters, flush: count == 0);
                var text = characters.AsSpan(0, characterCount);
                if (text.Contains('\0'))
                    throw FileWritingRefusals.NotText(plan.Target);

                if (format.IsTable)
                    end.Read(text);

                await stream.WriteAsync(bytes.AsMemory(0, count), token);
                copiedBytes += count;
            }
            while (count > 0);

            return copiedBytes == plan.PreviousBytes ? end : throw FileWritingRefusals.NotConfirmed(plan.Target);
        }
        catch (DecoderFallbackException)
        {
            throw FileWritingRefusals.NotText(plan.Target);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
            ArrayPool<char>.Shared.Return(characters);
        }
    }
}