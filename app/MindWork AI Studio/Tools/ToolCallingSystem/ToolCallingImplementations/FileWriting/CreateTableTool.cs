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
/// Nor does the model compute anything: whatever follows from other cells is a formula, which the runtime checks and
/// computes, see TableComputation. An Excel file holds the formulas together with their results, a CSV or TSV file the
/// results alone. Since the runtime computes before the user confirms the call, nobody is asked about a table with a
/// formula which does not work.<br/><br/>
///
/// Rows go only into a table with the same columns. When they differ, the model learns the names of those in the file, or
/// it could not go on. They are the only thing a tool which writes files tells about the content of one, so they pass the
/// filter for prompt injections, and stay unsaid for a file in a local data source.<br/><br/>
///
/// In place of a table, the model can name a stored result of the chat, whose values it would otherwise have to write out
/// one by one, see StoredResultTables.
/// </remarks>
public sealed class CreateTableTool(SettingsManager settingsManager, ToolSettingsService toolSettingsService, DefaultWriteFolder defaultWriteFolder, RustService rustService, AIGeneratedContentDisclosureService disclosureService, PromptInjectionGuardService guardService, ILogger<CreateTableTool> logger) : IToolImplementation
{
    private const string SHEET_ARGUMENT = "sheet";

    /// <summary>
    /// What leaving that argument out does, completing "Leave it out ...".
    /// </summary>
    private const string WITHOUT_SHEET = "to name the sheet after the file";

    /// <summary>
    /// What leaving out the ID of a stored result does, completing "Leave it out ...".
    /// </summary>
    private const string WITHOUT_STORED_RESULT = "to write the table of the other arguments";

    /// <summary>
    /// How long the ID of a stored result may be. The longest one an answer can hold is much shorter.
    /// </summary>
    private const int MAX_RESULT_ID_LENGTH = 40;

    /// <summary>
    /// What the instructions add once the chat may hold stored results.
    /// </summary>
    private const string STORED_RESULT_INSTRUCTIONS =
        """
        - To save a stored result, i.e., one which has an ID such as `r1`, pass its ID in `stored_result`, and empty lists as `columns` and `rows`. The tool then writes all of its values itself, so never write them out as `rows`. An Excel file holds the decimals, and the exact values on a second sheet when there are any. A CSV or TSV file holds the decimals only.
        """;

    /// <summary>
    /// How long counting what a replaced Excel file holds may keep the user waiting for the confirmation.
    /// </summary>
    private static readonly TimeSpan COUNTING_TIMEOUT = TimeSpan.FromSeconds(10);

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
            AllowedComponents = [Components.CHAT, Components.AGENT_MODE],
        },

        // The same level as for the other tools which write files, for the same reason, see FileWritingToolCollection:
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        SettingsOwnerId = FilesToolSettingsFields.OWNER_ID,
        SettingsSchema = FileWritingSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build(),

        // Those of a chat which offers no other tool for files, but the Mathematics tools, as when the user selects this
        // tool alone. A request gets the ones which fit the tools it offers, see ResolveSystemPromptInstructionsAsync,
        // while the token count below the message field reads these:
        SystemPromptInstructions = $"{BuildSystemPromptInstructions(bringsSharedRules: true, offersMathematics: true, offersReadFile: false)}\n{STORED_RESULT_INSTRUCTIONS}",
        Function = CreateFunction(takesStoredResults: true),
    };

    /// <summary>
    /// Describes the function.
    /// </summary>
    /// <param name="takesStoredResults">Whether the chat may hold stored results. Without any, the function says nothing about them.</param>
    private static ToolFunctionDefinition CreateFunction(bool takesStoredResults)
    {
        var parameters = TableArguments.AddTo(ToolParameterSchemaBuilder.Create()
                .RequiredString(FileWritingToolCalls.PATH_ARGUMENT, "The path of the file: the label of a folder listed in the description of this tool, followed by the path inside that folder, with / between the names and with the extension .xlsx, .csv, or .tsv, e.g., Reports/2026/Sales.xlsx for the folder Reports."))
            .OptionalString(SHEET_ARGUMENT, $"Optional: the name of the sheet, only for an Excel file. It has at most {WorkbookSheetName.MAX_CHARACTERS} characters. Without it, the sheet is named after the file.")
            .OptionalEnum(FileWritingToolCalls.IF_EXISTS_ARGUMENT, $"Optional: what to do when the file exists. {FileWritingToolCalls.REFUSE}, the default, leaves it as it is and reports an error; {FileWritingToolCalls.OVERWRITE} replaces it as a whole, which cannot be undone, and works only after you read the file as it is now; {FileWritingToolCalls.APPEND} adds the rows to the end of a CSV or TSV file, for which its columns have to be the same in the same order.", FileWritingToolCalls.GROWING_FILE_VALUES);

        if (takesStoredResults)
            parameters.OptionalString(StoredResultTables.STORED_RESULT_ARGUMENT, $"Optional: the ID of a stored calculation result, e.g., r1, to save all of its values in place of a table which you pass. The columns and the rows are empty lists then. A stored result takes no inputs and no sheet, and it becomes a file of its own, so {FileWritingToolCalls.APPEND} does not work for it.");

        return new()
        {
            Name = ToolSelectionRules.CREATE_TABLE_TOOL_ID,
            DescriptionForLLM = $"Create a table as an Excel file (.xlsx), a CSV file (.csv), or a TSV file (.tsv) on the computer of the user from columns with types and rows of cells, which may be formulas{(takesStoredResults ? ", or from a stored calculation result" : string.Empty)}. It can also add rows to an existing CSV or TSV file with the same columns, or replace an existing file. Missing subfolders are created. Returns the path and the size of the file, and the results of the formulas.",
            Parameters = parameters.Build(),
        };
    }

    /// <summary>
    /// Offers exactly the folders this chat may write into, and stored results only when the chat may hold some.
    /// </summary>
    public async ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context.ChatThread, defaultWriteFolder);
        return FileWritingToolCalls.DescribeFolders(CreateFunction(ToolSelectionRules.MayHaveStoredResults(context)), access.Roots);
    }

    /// <inheritdoc />
    public ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default)
    {
        var instructions = BuildSystemPromptInstructions(!FileWritingInstructions.ComeWithTheCollection(context), context.MayOffer(ToolSelectionRules.CALCULATE_TOOL_ID) && context.MayOffer(ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID), context.MayOffer(ToolSelectionRules.READ_FILE_TOOL_ID));
        return ValueTask.FromResult(ToolSelectionRules.MayHaveStoredResults(context) ? $"{instructions}\n{STORED_RESULT_INSTRUCTIONS}" : instructions);
    }

    /// <summary>
    /// Words the rules the model follows when it creates a table.
    /// </summary>
    /// <remarks>
    /// An Excel file is always written anew, so a model which adds a column to one would turn all of its formulas into
    /// fixed numbers, had it seen only their results. Read File shows it the formulas. Those which this tool refuses would
    /// get lost all the same, so the user decides about a new file first.
    /// </remarks>
    /// <param name="bringsSharedRules">Whether the rules for all tools which write files belong here, see FileWritingInstructions.</param>
    /// <param name="offersMathematics">Whether the request offers the Mathematics tools, which the user or the organization may have switched off.</param>
    /// <param name="offersReadFile">Whether the request offers Read File, which shows the formulas of an Excel file.</param>
    internal static string BuildSystemPromptInstructions(bool bringsSharedRules, bool offersMathematics, bool offersReadFile)
    {
        var replacedWorkbooks = offersReadFile
            ? """
              - Changing an Excel file, such as adding a column, means replacing it as a whole, and its other sheets, charts, and formatting get lost. Before that, read all of it with `read_file`, also one you wrote yourself, since the user may have changed its values and formulas. Keep the values as they are in the file now, and pass each of its `formulas` as a formula again, never its result. Adapt the cells in a formula to where they stand in the new table, and pass the value behind a name, such as an interest rate, in the `inputs` under the same name.
              - Do not replace an Excel file when one of its formulas cannot be carried over, since it reads another sheet or uses a function which is not in the list above, or when `read_file` could not show all of them. Tell the user which formulas are concerned, and offer to save the table as a new file next to it.
              """
            : "- Changing an Excel file, such as adding a column, means replacing it as a whole, and no tool of this chat shows what such a file holds now. So replace only one which you wrote in this very answer. In any other case, save the table as a new file next to the existing one, and tell the user that the new file lacks what stands only in the existing one, e.g., changes by the user, formulas, other sheets, charts, and formatting.";
        var sharedRules = bringsSharedRules ? $"{FileWritingInstructions.SHARED_RULES}\n\n" : string.Empty;
        var otherNumbers = offersMathematics
            ? "Take every other number you work out, also one for the `inputs` or for your answer, from `calculate`, and let `compute_symbolically` solve an equation or rearrange a formula before you write it into the cells."
            : "Write every other number which has to be computed as a formula, too, e.g., `=12*49.9`.";
        return $"""
                {sharedRules}Use `create_table` to save a table as an Excel file (`.xlsx`), a CSV file (`.csv`), or a TSV file (`.tsv`). The extension in `path` decides which of them it becomes. When the user names no format, choose `.xlsx`, which every spreadsheet opens alike and in which an ID such as 007 keeps its zeros and formulas go on computing. Choose `.csv` when another program is to read the table, or when it is going to grow.
                - Never compute anything in your head. Every value which follows from other cells is a formula, such as a sum, a share, or interest, and the tool computes it. {otherNumbers}
                - Give every column the type of what its cells hold. A column of the type `number`, `date`, or `boolean` takes nothing else but formulas, so a unit belongs in the name of the column, e.g., "Length in m", and a currency in its `format`.
                - Give every column with numbers, and every number in the `inputs`, the `format` its readers expect: money with two decimals and its currency, e.g., `#,##0.00 €`; percentages, such as interest rates, as `0.0%`, for which the cell holds 0.035 and not 3.5; very large and very small numbers as `0.00E+00`; anything else with as many decimals as are usual for it, e.g., `0.000`. Years and other numbers which nobody computes with get no separators between their thousands: leave their `format` empty.
                - The tool chooses the separator, the quotes, and the decimal mark which the spreadsheets of the user expect. Always pass numbers with a point before their decimals, whatever the language of the user.
                - A formula stands in a column of any type but `text`, where it would stay a text: in a column of the type `date` when its result is a day, and in one of the type `formula` when its result is a text.
                - In a formula, the columns are A, B, and so on, and row 1 is the header, so the first of the `rows` is row 2: `=B2*C2` in the first one, `=B3*C3` in the next one, and `=SUM(D2:D11)` below ten of them. A formula reads only the cells of its own table and the `inputs`.
                - Write formulas in the English notation, whatever the language of the user, e.g., `=IF(B2>=0.5,"high","low")`: with the English names of the functions, commas between arguments, and a point before decimals. The spreadsheet shows them in the language of the user. The `format` only changes how a number looks, and the cell keeps all of its digits. Use `ROUND` where the value itself has to be rounded, such as the amounts of an invoice, whose sum has to match them.
                - A formula can use these functions and no others: {string.Join(", ", TableFormulaFunctions.NAMES)}. There is no `TEXT`, since its formats differ from language to language.
                - An assumption which the user may want to change, such as an interest rate or a growth rate, belongs in the `inputs`, under a name in the language of the user, and the formulas use that name. An Excel file holds the `inputs` on a sheet of their own, whose name the tool returns.
                - A CSV or TSV file holds the results of the formulas instead of the formulas themselves, rounded to the decimals of their `format`, and none of the `inputs`. To save the same table in another format, pass the same `columns`, `rows`, and `inputs` with another extension in `path`. Rows which are added to a file hold no formulas and use no `inputs`.
                - The tool computes the formulas and returns their results. When you mention a number of the table in your answer, take it from there.
                - Rows can be added only to CSV and TSV files. Pass a long table in parts there: create the file with the first rows, then add the others with `if_exists` set to `append` and with the same `columns`. An Excel file holds one table and is always written as a whole.
                {replacedWorkbooks}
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

    public IReadOnlySet<string> ContentTraceArgumentNames { get; } = new HashSet<string>(StringComparer.Ordinal) { TableArguments.COLUMNS_ARGUMENT, TableArguments.ROWS_ARGUMENT, TableArguments.INPUTS_ARGUMENT };

    public string GetDisplayName() => TB("Create Table");

    public string GetDescription() => TA("Lets the AI save a table as an Excel file with formulas, or as a CSV or TSV file on your computer, and add rows to a CSV or TSV file. AI Studio computes the formulas. You confirm every new file and, each time, every change to an existing one.");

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
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context, defaultWriteFolder);
        return access.Plan(ResolveTarget(request, access), request.Mode, bytes: null).Requirement;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Names the file by its full path: the user confirms the call, and the model never sees it.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context, defaultWriteFolder);
        return request.StoredResultId is null
            ? await this.DescribeRequestAsync(request, access, I18N.I.Culture.Name, context.PromptInjectionScope, token)
            : await this.DescribeStoredResultAsync(await StoredResultTables.PlanAsync(request, ResolveTarget(request, access), access, context.CalculationResults, token), token);
    }

    /// <inheritdoc />
    public async ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context, defaultWriteFolder);
        return FileWritingToolCalls.OfferOtherFolder(arguments.GetRawText(), request.Path, request.Mode, access);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var access = await FileWritingToolCalls.LoadAccessAsync(toolSettingsService, context, defaultWriteFolder);
        var target = ResolveTarget(request, access);
        if (request.StoredResultId is not null)
            return await StoredResultTables.SaveAsync(await StoredResultTables.PlanAsync(request, target, access, context.CalculationResults, token), request.Mode, access, I18N.I.Culture.Name, context, logger, token);

        var table = await this.ComputeAsync(request, target, access, I18N.I.Culture.Name, token);
        if (TableFileFormat.OfPath(request.Path) is TableFileFormat.XLSX)
            return await this.CreateWorkbookAsync(request, table, target, access, context, token);

        var plan = await PlanAsync(request, table, target, access, I18N.I.Culture.Name, logger, token);
        if (plan.OtherColumns is { } otherColumns)
            throw await this.RefuseOtherColumnsAsync(request, target, otherColumns, context.PromptInjectionScope);

        var outcome = await TextTables.WriteAsync(plan, request.Mode, access, context.ConfirmedRequirement, logger, token);
        var details = TextTables.DescribeFormat(plan.Format);
        if (table.InputNames.Count > 0)
            details["inputs_not_in_file"] = new JsonArray([..table.InputNames.Select(name => JsonValue.Create(name))]);

        return this.Report(request, table, outcome, context, details);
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
        if (ToolArgumentReader.ReadOptionalLine(arguments, StoredResultTables.STORED_RESULT_ARGUMENT, MAX_RESULT_ID_LENGTH, WITHOUT_STORED_RESULT) is { } storedResultId)
            return ReadStoredResultRequest(arguments, path, mode, storedResultId);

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

        if (format is TableFileFormat.XLSX && mode is FileWriteMode.APPEND)
            throw new ArgumentException($"Rows can be added only to a CSV or TSV file, but argument '{FileWritingToolCalls.IF_EXISTS_ARGUMENT}' was '{FileWritingToolCalls.APPEND}' for the Excel file '{path}'.");

        var formulaCount = table.CountFormulas();
        if (mode is FileWriteMode.APPEND && formulaCount > 0)
            throw new ArgumentException($"Formulas are computed only in a table which is written as a whole, since they may read all of its rows, but argument '{FileWritingToolCalls.IF_EXISTS_ARGUMENT}' was '{FileWritingToolCalls.APPEND}', and {formulaCount} of the cells hold a formula.");

        if (mode is FileWriteMode.APPEND && table.Inputs.Count > 0)
            throw new ArgumentException($"Only formulas use input values, and rows which are added to a file hold none, but argument '{FileWritingToolCalls.IF_EXISTS_ARGUMENT}' was '{FileWritingToolCalls.APPEND}', and argument '{TableArguments.INPUTS_ARGUMENT}' had {table.Inputs.Count} values.");

        if (format is TableFileFormat.XLSX || formulaCount > 0 || table.Inputs.Count > 0)
            Workbooks.Check(table);

        return new(path, table, mode, sheet);
    }

    /// <summary>
    /// Reads a call which saves a stored result.
    /// </summary>
    /// <remarks>
    /// Whatever belongs to a table is refused next to it rather than ignored: the user would confirm a file which holds
    /// something else than the model meant to write.
    /// </remarks>
    private static CreateTableRequest ReadStoredResultRequest(JsonElement arguments, string path, FileWriteMode mode, string id)
    {
        List<string> others = [..TableArguments.FindFilled(arguments)];
        if (ToolArgumentReader.ReadOptionalLine(arguments, SHEET_ARGUMENT, WorkbookSheetName.MAX_CHARACTERS, WITHOUT_SHEET) is not null)
            others.Add(SHEET_ARGUMENT);

        if (others.Count > 0)
            throw new ArgumentException($"A stored result is saved with its own columns, rows, and sheets, but argument '{StoredResultTables.STORED_RESULT_ARGUMENT}' was '{TableCellReport.Echo(id)}', and these arguments had values as well: {string.Join(", ", others.Select(name => $"'{name}'"))}.");

        return mode is not FileWriteMode.APPEND
            ? new(path, new([], []), mode, Sheet: null) { StoredResultId = id }
            : throw new ArgumentException($"A stored result becomes a file of its own, but argument '{FileWritingToolCalls.IF_EXISTS_ARGUMENT}' was '{FileWritingToolCalls.APPEND}', and argument '{StoredResultTables.STORED_RESULT_ARGUMENT}' was '{TableCellReport.Echo(id)}'.");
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
    /// Computes the formulas of a call.
    /// </summary>
    /// <exception cref="ToolExecutionBlockedException">The file may not be written at all, which shows before anything is computed, or the runtime failed.</exception>
    /// <exception cref="ArgumentException">A formula cannot be computed.</exception>
    private Task<ComputedTable> ComputeAsync(CreateTableRequest request, FileWriteTarget target, FileWritingAccess access, string ietfTag, CancellationToken token)
    {
        access.Plan(target, request.Mode, bytes: null);
        return TableComputation.ComputeAsync(request.Table, target, ietfTag, rustService, logger, token);
    }

    /// <summary>
    /// Finds out how the table of a call goes into its CSV or TSV file.
    /// </summary>
    /// <param name="request">The call, as ReadRequest read it.</param>
    /// <param name="table">Its table, see ComputeAsync.</param>
    /// <param name="target">The file, see ResolveTarget.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="ietfTag">The IETF tag of the language of AI Studio; empty while none is loaded.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The call adds to a file which cannot be read, or which holds no text.</exception>
    internal static Task<TextTablePlan> PlanAsync(CreateTableRequest request, ComputedTable table, FileWriteTarget target, FileWritingAccess access, string ietfTag, ILogger logger, CancellationToken token) =>
        TextTables.PlanAsync(table, request.Mode, target, TableFileFormat.OfPath(request.Path) is TableFileFormat.TSV, ietfTag, access, logger, token);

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
        var table = await this.ComputeAsync(request, target, access, ietfTag, token);

        // How large an Excel file becomes shows only once it is complete:
        if (TableFileFormat.OfPath(request.Path) is TableFileFormat.XLSX)
        {
            var workbookPlan = access.Plan(target, request.Mode, bytes: null);
            return new([..FileWritingToolCalls.DescribeWithoutSize(workbookPlan), ..await this.DescribeReplacedWorkbookAsync(workbookPlan, token), ..DescribeTable(request.Table, isAppended: false, isWorkbook: true)]);
        }

        var plan = await PlanAsync(request, table, target, access, ietfTag, logger, token);
        if (plan.OtherColumns is { } otherColumns)
            return access.Plan(target, request.Mode, bytes: null).IsByAIAlone || !this.MayNameColumns(target)
                ? throw await this.RefuseOtherColumnsAsync(request, target, otherColumns, reportingScope)
                : new([new(TB("The AI wants to add rows to the table '{0}', but that table has other columns, so nothing will be added. The AI wants to learn the names of these columns to adapt its rows."), [ToolCallValue.OfPath(target.FullPath)])]);

        var filePlan = access.Plan(target, request.Mode, plan.Bytes);
        return new([..FileWritingToolCalls.Describe(filePlan, plan.Bytes), ..DescribeTable(request.Table, isAppended: plan.FollowedBytes > 0, isWorkbook: false)]);
    }

    /// <summary>
    /// Says that a call is about to save a stored result, for the user who confirms it.
    /// </summary>
    /// <remarks>
    /// How large the file becomes shows only once it is complete, also for a CSV or TSV file.
    /// </remarks>
    /// <param name="plan">How the result goes into its file.</param>
    /// <param name="token">The cancellation token of the call.</param>
    private async Task<ToolCallDescription> DescribeStoredResultAsync(StoredResultTablePlan plan, CancellationToken token)
    {
        var losses = plan.Format is TableFileFormat.XLSX ? await this.DescribeReplacedWorkbookAsync(plan.FilePlan, token) : [];
        return new([..FileWritingToolCalls.DescribeWithoutSize(plan.FilePlan), ..losses, ..StoredResultTables.Describe(plan)]);
    }

    /// <summary>
    /// Says what gets lost with an Excel file which the AI replaces, unless the AI wrote the whole file in this chat.
    /// </summary>
    /// <remarks>
    /// Whoever asks for another column in an Excel file expects the file to stay as it is otherwise. This tool writes a file
    /// anew, though, with one table and nothing else, so the user learns how much is at stake. The model learns nothing of it.
    /// </remarks>
    /// <param name="plan">What the call will do.</param>
    /// <param name="token">The cancellation token of the call.</param>
    private async Task<IReadOnlyList<ToolCallSentence>> DescribeReplacedWorkbookAsync(FileWritePlan plan, CancellationToken token)
    {
        if (plan.Action is not FileWriteAction.OVERWRITE || plan.WasByAIAlone)
            return [];

        List<ToolCallSentence> sentences =
        [
            new(TB("Afterwards, the file will hold only the new table.")),
            new(TB("Everything else in the file gets lost, such as other sheets, charts, and formatting.")),
        ];

        //
        // The runtime looks through the whole file. The user would rather read the question than wait for the numbers of a
        // huge file, and a file which nobody can read has none:
        //
        using var timeoutTokenSource = new CancellationTokenSource(COUNTING_TIMEOUT);
        using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(timeoutTokenSource.Token, token);
        var content = await rustService.CountWorkbookContentAsync(plan.Target.PhysicalPath, cancellationTokenSource.Token);
        token.ThrowIfCancellationRequested();

        if (content is { FormulaCount: { } formulaCount })
            sentences.Add(new(TB("The number of sheets in the file is {0} now, and the number of its formulas is {1}."), [ToolCallValue.Of(content.SheetCount), ToolCallValue.Of(formulaCount)]));
        else if (content is not null)
            sentences.Add(new(TB("The number of sheets in the file is {0} now."), [ToolCallValue.Of(content.SheetCount)]));

        return sentences;
    }

    private async Task<ToolExecutionResult> CreateWorkbookAsync(CreateTableRequest request, ComputedTable table, FileWriteTarget target, FileWritingAccess access, ToolExecutionContext context, CancellationToken token)
    {
        var sheetName = request.Sheet ?? WorkbookSheetName.OfFile(request.Path);
        var outcome = await Workbooks.WriteAsync(table, request.Mode, sheetName, target, disclosureService.PlainDisclosure, access, context.ConfirmedRequirement, logger, token);
        var details = new JsonObject { ["sheet"] = sheetName };

        // The name is in the language of the user, so the model could only guess it:
        if (table.InputNames.Count > 0)
            details["inputs_sheet"] = WorkbookInputSheet.NextTo(sheetName).Name;

        return this.Report(request, table, outcome, context, details);
    }

    /// <summary>
    /// Tells the model what became of a table, without repeating what it passed.
    /// </summary>
    private ToolExecutionResult Report(CreateTableRequest request, ComputedTable table, FileWriteOutcome outcome, ToolExecutionContext context, JsonObject details)
    {
        logger.LogInformation("Wrote a table for the AI. ToolCallId={ToolCallId}, Format={Format}, Action={Action}, RowCount={RowCount}, ColumnCount={ColumnCount}, FormulaCount={FormulaCount}, Bytes={Bytes}", context.ToolCallId, TableFileFormat.OfPath(request.Path), outcome.Plan.Action, request.Table.Rows.Count, request.Table.Columns.Count, request.Table.CountFormulas(), outcome.File.SizeBytes);

        var result = FileWritingToolCalls.DescribeResult(outcome);
        result["rows"] = request.Table.Rows.Count;
        result["columns"] = request.Table.Columns.Count;
        foreach (var (name, value) in details)
            result[name] = value?.DeepClone();

        TableComputation.AddTo(result, table);

        return new ToolExecutionResult
        {
            JsonContent = result,
            WrittenFiles = [outcome.File],
            KnownFileContents = outcome.KnownContents,
            ComputedFormulas = request.Table.CountFormulas(),
        };
    }

    private static IEnumerable<ToolCallSentence> DescribeTable(TableData table, bool isAppended, bool isWorkbook)
    {
        yield return isAppended
            ? new(TB("The number of new rows is {0}."), [ToolCallValue.Of(table.Rows.Count)])
            : new(TB("The number of rows below the header is {0}, and the number of columns is {1}."), [ToolCallValue.Of(table.Rows.Count), ToolCallValue.Of(table.Columns.Count)]);

        if (table.CountFormulas() is var formulaCount and > 0)
            yield return isWorkbook
                ? new(TB("The number of formulas, which AI Studio computed itself, is {0}."), [ToolCallValue.Of(formulaCount)])
                : new(TB("The number of formulas, which AI Studio computed itself, is {0}, and the file will hold only their results."), [ToolCallValue.Of(formulaCount)]);

        if (table.Inputs.Count > 0)
            yield return isWorkbook
                ? new(TB("The number of input values, which stand on a sheet of their own, is {0}."), [ToolCallValue.Of(table.Inputs.Count)])
                : new(TB("The number of input values is {0}, and the file will not hold them."), [ToolCallValue.Of(table.Inputs.Count)]);
    }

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