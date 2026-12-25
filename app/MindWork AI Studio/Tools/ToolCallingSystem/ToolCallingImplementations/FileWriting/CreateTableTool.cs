using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Creates an Excel, CSV, or TSV file from a table the model passed, and adds rows to a CSV or TSV file which exists.
/// </summary>
/// <remarks>
/// The model passes the columns with their types and the cells, see TableArguments, never the text of the file: separators,
/// quotes, and decimal marks depend on the language of the spreadsheet, and a model gets them wrong in a long table. How
/// firmly the user confirms a call is the same as for every tool which writes files, see WriteFileTool. An Excel file
/// takes one more look at the table, whose cells it may not be able to hold, see Workbooks.<br/><br/>
///
/// Rows go only into a table with the same columns. When they differ, the model learns the names of those in the file, or
/// it could not go on. They are the only thing a tool which writes files tells about the content of one, so they pass the
/// filter for prompt injections, and stay unsaid for a file in a local data source.
/// </remarks>
public sealed class CreateTableTool(SettingsManager settingsManager, ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, AIGeneratedContentDisclosureService disclosureService, PromptInjectionGuardService guardService, ILogger<CreateTableTool> logger) : IToolImplementation
{
    private const string SHEET_ARGUMENT = "sheet";

    /// <summary>
    /// What leaving that argument out does, completing "Leave it out ...".
    /// </summary>
    private const string WITHOUT_SHEET = "to name the sheet after the file";

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CreateTableTool).Namespace, nameof(CreateTableTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(CreateTableTool).Namespace, nameof(CreateTableTool));

    public string ImplementationKey => ToolSelectionRules.CREATE_TABLE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.CREATE_TABLE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.CREATE_TABLE_TOOL_ID,

        // The user chooses the folders in the chat, and confirms every call there, see FindFilesTool:
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT],
        },

        // The same level as for the other tools which write files, for the same reason, see FileWritingToolCollection:
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FileWritingSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),

        // Those of a chat which offers no other tool for writing files, but the Mathematics tools, as when the user
        // selects this tool alone. A request gets the ones which fit the tools it offers, see
        // ResolveSystemPromptInstructionsAsync, while the token count below the message field reads these:
        SystemPromptInstructions = BuildSystemPromptInstructions(bringsSharedRules: true, offersCalculate: true),
        Function = new()
        {
            Name = ToolSelectionRules.CREATE_TABLE_TOOL_ID,
            DescriptionForLLM = "Create a table as an Excel file (.xlsx), a CSV file (.csv), or a TSV file (.tsv) on the computer of the user from columns with types and rows of cells. It can also add rows to an existing CSV or TSV file with the same columns, or replace an existing file. Missing subfolders are created. Returns the path and the size of the file.",
            Parameters = TableArguments.AddTo(ToolParameterSchemaBuilder.Create()
                    .RequiredString(FileWritingToolCalls.PATH_ARGUMENT, "The path of the file: the label of a folder listed in the description of this tool, followed by the path inside that folder, with / between the names and with the extension .xlsx, .csv, or .tsv, e.g., Reports/2026/Sales.xlsx for the folder Reports."))
                .OptionalString(SHEET_ARGUMENT, $"Optional: the name of the sheet, only for an Excel file. It has at most {WorkbookSheetName.MAX_CHARACTERS} characters. Without it, the sheet is named after the file.")
                .OptionalEnum(FileWritingToolCalls.IF_EXISTS_ARGUMENT, $"Optional: what to do when the file exists. {FileWritingToolCalls.REFUSE}, the default, leaves it as it is and reports an error; {FileWritingToolCalls.OVERWRITE} replaces it as a whole, which cannot be undone; {FileWritingToolCalls.APPEND} adds the rows to the end of a CSV or TSV file, for which its columns have to be the same in the same order.", FileWritingToolCalls.GROWING_FILE_VALUES)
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

    /// <inheritdoc />
    public ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(BuildSystemPromptInstructions(!FileWritingInstructions.ComeWithTheCollection(context), context.MayOffer(ToolSelectionRules.CALCULATE_TOOL_ID)));

    /// <summary>
    /// Words the rules the model follows when it creates a table.
    /// </summary>
    /// <param name="bringsSharedRules">Whether the rules for all tools which write files belong here, see FileWritingInstructions.</param>
    /// <param name="offersCalculate">Whether the request offers the Mathematics tools, which the user or the organization may have switched off.</param>
    internal static string BuildSystemPromptInstructions(bool bringsSharedRules, bool offersCalculate)
    {
        var sharedRules = bringsSharedRules ? $"{FileWritingInstructions.SHARED_RULES}\n\n" : string.Empty;
        var computing = offersCalculate ? "compute it with `calculate`, never in your head, and pass the value." : "compute it and pass the value.";
        return $"""
                {sharedRules}Use `create_table` to save a table as an Excel file (`.xlsx`), a CSV file (`.csv`), or a TSV file (`.tsv`). The extension in `path` decides which of them it becomes. When the user names no format, choose `.xlsx`, which every spreadsheet opens alike and in which an ID such as 007 keeps its zeros. Choose `.csv` when another program is to read the table, or when it is going to grow.
                - Give every column the type of what its cells hold. A column of the type `number`, `date`, or `boolean` takes nothing else, so a unit belongs in the name of the column, e.g., "Price in €".
                - The tool chooses the separator, the quotes, and the decimal mark which the spreadsheets of the user expect. Always pass numbers with a point before their decimals, whatever the language of the user.
                - It writes values, never formulas. When the table needs a sum or another result, {computing}
                - Rows can be added only to CSV and TSV files. Pass a long table in parts there: create the file with the first rows, then add the others with `if_exists` set to `append` and with the same `columns`. An Excel file holds one sheet and is always written as a whole.
                """;
    }

    public string Icon => AppIcons.CREATE_TABLE;

    // Only the names of the columns of an existing file come from outside, and the tool filters them:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The file stays on this computer:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    // A file on the computer of the user, see IToolImplementation.ApprovalRequirement:
    public ToolApprovalRequirement ApprovalRequirement => ToolApprovalRequirement.ALWAYS;

    // The trace shows the path, which the user confirmed:
    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public IReadOnlySet<string> ContentTraceArgumentNames { get; } = new HashSet<string>(StringComparer.Ordinal) { TableArguments.COLUMNS_ARGUMENT, TableArguments.ROWS_ARGUMENT };

    public string GetDisplayName() => TB("Create Table");

    public string GetDescription() => TA("Lets the AI save a table as an Excel, CSV, or TSV file on your computer, and add rows to a CSV or TSV file. You confirm every new file and, each time, every change to an existing one.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetLabel(fieldName) ?? TB(fieldDefinition.Title);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDescription(fieldName) ?? TB(fieldDefinition.Description);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => FileWritingSettingsFields.GetDefaultValue(fieldName, defaultWriteFolder);

    /// <inheritdoc />
    /// <remarks>
    /// The same as Write File reports: this tool has a settings dialog of its own, which shows the same settings.
    /// </remarks>
    public IReadOnlyList<string> GetSettingsWarnings(IReadOnlyDictionary<string, string> settingsValues) => FileWritingSettingsFields.GetWarnings(settingsValues, defaultWriteFolder);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(FileWritingSettingsFields.Validate(settingsValues));

    /// <inheritdoc />
    public async ValueTask<ToolApprovalRequirement> GetCallApprovalRequirementAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return access.Plan(ResolveTarget(request, access), request.Mode, bytes: null).Requirement;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return await this.DescribeRequestAsync(request, access, I18N.I.Culture.Name, context.PromptInjectionScope, token);
    }

    /// <inheritdoc />
    public async ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return FileWritingToolCalls.OfferOtherFolder(arguments.GetRawText(), request.Path, request.Mode, access);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        var target = ResolveTarget(request, access);
        if (TableFileFormat.OfPath(request.Path) is TableFileFormat.XLSX)
            return await this.CreateWorkbookAsync(request, target, access, context, token);

        var plan = await PlanAsync(request, target, access, I18N.I.Culture.Name, logger, token);
        if (plan.OtherColumns is { } otherColumns)
            throw await this.RefuseOtherColumnsAsync(request, target, otherColumns, context.PromptInjectionScope);

        var outcome = await TextTables.WriteAsync(plan, request.Mode, access, context.ConfirmedRequirement, logger, token);
        return this.Report(request, outcome, context, new()
        {
            ["separator"] = plan.Format.Separator is TableTextFormat.TAB ? "tab" : plan.Format.Separator.ToString(),
            ["decimal_mark"] = plan.Format.DecimalMark.ToString(),
        });
    }

    /// <summary>
    /// Reads the table the model asked to create.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <exception cref="ArgumentException">An argument is missing or wrong.</exception>
    internal static CreateTableRequest ReadRequest(JsonElement arguments)
    {
        var path = FileWritingAccess.ReadPath(arguments, FileWritingToolCalls.PATH_ARGUMENT);
        var mode = FileWritingToolCalls.ReadGrowingFileMode(arguments);
        var table = TableArguments.Read(arguments);
        if (mode is FileWriteMode.APPEND && table.Rows.Count == 0)
            throw new ArgumentException($"Argument '{TableArguments.ROWS_ARGUMENT}' is empty, so there is nothing to append.");

        // A file of any other type is refused later, see ResolveTarget:
        var format = TableFileFormat.OfPath(path);
        var sheet = ToolArgumentReader.ReadOptionalLine(arguments, SHEET_ARGUMENT, WorkbookSheetName.MAX_CHARACTERS, WITHOUT_SHEET);
        if (sheet is not null && format is TableFileFormat.CSV or TableFileFormat.TSV)
            throw new ArgumentException($"Only an Excel file has a sheet with a name, but argument '{SHEET_ARGUMENT}' was '{TableCellReport.Echo(sheet)}' for '{path}'. Leave it out for any other file.");

        if (sheet is not null && !WorkbookSheetName.IsValid(sheet))
            throw new ArgumentException($"The name of a sheet holds none of the characters {string.Join(' ', WorkbookSheetName.FORBIDDEN_CHARACTERS.AsEnumerable())}, neither begins nor ends with an apostrophe, and is not '{WorkbookSheetName.RESERVED_NAME}', but argument '{SHEET_ARGUMENT}' was '{TableCellReport.Echo(sheet)}'.");

        if (format is TableFileFormat.XLSX)
        {
            if (mode is FileWriteMode.APPEND)
                throw new ArgumentException($"Rows can be added only to a CSV or TSV file, but argument '{FileWritingToolCalls.IF_EXISTS_ARGUMENT}' was '{FileWritingToolCalls.APPEND}' for the Excel file '{path}'.");

            Workbooks.Check(table);
        }

        return new(path, table, mode, sheet);
    }

    /// <summary>
    /// Finds the file of a call.
    /// </summary>
    /// <exception cref="ToolExecutionBlockedException">It may not be written, or holds no table by its name.</exception>
    internal static FileWriteTarget ResolveTarget(CreateTableRequest request, FileWritingAccess access)
    {
        // First, since no folder would help such a file:
        var format = TableFileFormat.OfPath(request.Path);
        if (format is TableFileFormat.NONE)
            throw FileWritingRefusals.NoTableFormat(request.Path);

        // A link may lead to a file of another type, which would then hold a table:
        var target = access.ResolveTarget(request.Path);
        return TableFileFormat.OfPath(target.PhysicalPath) == format ? target : throw FileWritingRefusals.NoTableFormat(target.DisplayPath);
    }

    /// <summary>
    /// Finds out how the table of a call goes into its CSV or TSV file.
    /// </summary>
    /// <param name="request">The table, as ReadRequest read it.</param>
    /// <param name="target">The file, see ResolveTarget.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="ietfTag">The IETF tag of the language of AI Studio; empty while none is loaded.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The call adds to a file which cannot be read, or which holds no text.</exception>
    internal static Task<TextTablePlan> PlanAsync(CreateTableRequest request, FileWriteTarget target, FileWritingAccess access, string ietfTag, ILogger logger, CancellationToken token) =>
        TextTables.PlanAsync(request, target, TableFileFormat.OfPath(request.Path) is TableFileFormat.TSV, ietfTag, access, logger, token);

    /// <summary>
    /// Says what a call is about to do, for the user who confirms it.
    /// </summary>
    /// <remarks>
    /// Rows with other columns than the file are never added. The refusal names the columns of the file, though, so the
    /// user decides on that much, unless there is nothing to decide: the AI wrote the whole file in this chat, or it must
    /// not learn the names at all, see MayNameColumns.
    /// </remarks>
    /// <param name="request">The table, as ReadRequest read it.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="ietfTag">The IETF tag of the language of AI Studio; empty while none is loaded.</param>
    /// <param name="reportingScope">Where a refusal reports the prompt injections it found in the names of the columns.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The tool refuses the call.</exception>
    internal async Task<ToolCallDescription> DescribeRequestAsync(CreateTableRequest request, FileWritingAccess access, string ietfTag, PromptInjectionReportingScope? reportingScope, CancellationToken token)
    {
        var target = ResolveTarget(request, access);

        // How large an Excel file becomes shows only once it is complete:
        if (TableFileFormat.OfPath(request.Path) is TableFileFormat.XLSX)
            return new([..FileWritingToolCalls.DescribeWithoutSize(access.Plan(target, request.Mode, bytes: null)), DescribeTable(request.Table, isAppended: false)]);

        var plan = await PlanAsync(request, target, access, ietfTag, logger, token);
        if (plan.OtherColumns is { } otherColumns)
            return access.Plan(target, request.Mode, bytes: null).IsByAIAlone || !this.MayNameColumns(target)
                ? throw await this.RefuseOtherColumnsAsync(request, target, otherColumns, reportingScope)
                : new([new(TB("The AI wants to add rows to the table '{0}', but that table has other columns, so nothing will be added. The AI wants to learn the names of these columns to adapt its rows."), [ToolCallValue.OfPath(target.FullPath)])]);

        var filePlan = access.Plan(target, request.Mode, plan.Bytes);
        return new([..FileWritingToolCalls.Describe(filePlan, plan.Bytes), DescribeTable(request.Table, isAppended: plan.FollowedBytes > 0)]);
    }

    private async Task<ToolExecutionResult> CreateWorkbookAsync(CreateTableRequest request, FileWriteTarget target, FileWritingAccess access, ToolExecutionContext context, CancellationToken token)
    {
        // Whether the file may be written at all shows before it comes about:
        access.Plan(target, request.Mode, bytes: null);
        var sheetName = request.Sheet ?? WorkbookSheetName.OfFile(request.Path);
        var outcome = await Workbooks.WriteAsync(request, sheetName, target, disclosureService.PlainDisclosure, access, context.ConfirmedRequirement, logger, token);
        return this.Report(request, outcome, context, new() { ["sheet"] = sheetName });
    }

    /// <summary>
    /// Tells the model what became of a table, without repeating it.
    /// </summary>
    private ToolExecutionResult Report(CreateTableRequest request, FileWriteOutcome outcome, ToolExecutionContext context, JsonObject details)
    {
        logger.LogInformation("Wrote a table for the AI. ToolCallId={ToolCallId}, Format={Format}, Action={Action}, RowCount={RowCount}, ColumnCount={ColumnCount}, Bytes={Bytes}", context.ToolCallId, TableFileFormat.OfPath(request.Path), outcome.Plan.Action, request.Table.Rows.Count, request.Table.Columns.Count, outcome.File.SizeBytes);

        var result = FileWritingToolCalls.DescribeResult(outcome);
        result["rows"] = request.Table.Rows.Count;
        result["columns"] = request.Table.Columns.Count;
        foreach (var (name, value) in details)
            result[name] = value?.DeepClone();

        return new ToolExecutionResult
        {
            JsonContent = result,
            WrittenFiles = [outcome.File],
        };
    }

    private static ToolCallSentence DescribeTable(TableData table, bool isAppended) => isAppended
        ? new(TB("The number of new rows is {0}."), [ToolCallValue.Of(table.Rows.Count)])
        : new(TB("The number of rows below the header is {0}, and the number of columns is {1}."), [ToolCallValue.Of(table.Rows.Count), ToolCallValue.Of(table.Columns.Count)]);

    /// <summary>
    /// Refuses rows whose columns are not those of the file, and names the columns of the file where the model may learn them.
    /// </summary>
    private async Task<ToolExecutionBlockedException> RefuseOtherColumnsAsync(CreateTableRequest request, FileWriteTarget target, IReadOnlyList<string> otherColumns, PromptInjectionReportingScope? reportingScope) =>
        FileWritingRefusals.OtherColumns(target, otherColumns.Count, await this.FilterColumnsAsync(target, otherColumns, reportingScope), request.Table.Columns);

    /// <summary>
    /// Whether the model may learn the names of the columns of a file.
    /// </summary>
    /// <remarks>
    /// A file in a local data source is as sensitive as that data source says, see LocalFileRequirements, and a refusal
    /// raises no requirement of the chat.
    /// </remarks>
    private bool MayNameColumns(FileWriteTarget target) => LocalFileRequirements.Create(settingsManager.ConfigurationData).DataSourcesOf(target.FullPath).Count == 0;

    /// <summary>
    /// Prepares the names of the columns of a file for the model.
    /// </summary>
    /// <returns>The first names, filtered for prompt injections; null when the model must not learn them.</returns>
    private async Task<IReadOnlyList<string>?> FilterColumnsAsync(FileWriteTarget target, IReadOnlyList<string> names, PromptInjectionReportingScope? reportingScope)
    {
        if (!this.MayNameColumns(target))
            return null;

        var source = PromptInjectionSource.FileContent(target.FullPath);
        return await guardService.SanitizeAsync([..names.Take(FileWritingRefusals.MAX_LISTED_COLUMNS).Select(name => PromptInjectionText.OfName(name.Shorten(FileWritingRefusals.MAX_COLUMN_CHARACTERS), source))], reportingScope);
    }
}