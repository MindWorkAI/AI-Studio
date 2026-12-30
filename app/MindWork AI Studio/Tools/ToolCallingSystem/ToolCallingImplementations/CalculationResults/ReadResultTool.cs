using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// Lets the model look into a stored calculation result: read its entries, also those of a single row or column, search them, and find the outermost ones. Of a table, it returns whole rows.
/// </summary>
/// <remarks>
/// A tool which stores a long result tells the model rounded decimals only, see CalculationResultStore. To compute with
/// such a result, the model names its ID and needs no entry of it. For everything else, such as a question about a
/// single entry, it asks this tool.<br/><br/>
///
/// Nobody selects the tool. It offers itself next to the tools which store results, and in a chat which holds some
/// already, see ToolActivation.CONTEXT. It stands outside of their collections, since it reads the results of all of
/// them.<br/><br/>
///
/// A chat which somebody imports brings its results along, so whatever the file says besides numbers passes the filter,
/// see StoredResultTexts.
/// </remarks>
public sealed class ReadResultTool(PromptInjectionGuardService guardService) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ReadResultTool).Namespace, nameof(ReadResultTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ReadResultTool).Namespace, nameof(ReadResultTool));

    private const string ID_ARGUMENT = "id";
    private const string FIND_ARGUMENT = "find";
    private const string VALUE_ARGUMENT = "value";
    private const string FROM_ARGUMENT = "from";
    private const string COLUMN_ARGUMENT = "column";

    /// <summary>
    /// How long the text or the number may be which the entries are compared with.
    /// </summary>
    private const int MAX_VALUE_LENGTH = 200;

    /// <summary>
    /// How much of a wrong ID a refusal repeats back to the model.
    /// </summary>
    private const int MAX_SHOWN_ID_LENGTH = 40;

    private static readonly Dictionary<string, ResultEntrySelection> SELECTIONS = new(StringComparer.Ordinal)
    {
        ["all"] = ResultEntrySelection.ALL,
        ["row"] = ResultEntrySelection.ROW,
        ["column"] = ResultEntrySelection.COLUMN,
        ["text"] = ResultEntrySelection.TEXT,
        ["greater_than"] = ResultEntrySelection.GREATER_THAN,
        ["less_than"] = ResultEntrySelection.LESS_THAN,
        ["largest"] = ResultEntrySelection.LARGEST,
        ["smallest"] = ResultEntrySelection.SMALLEST,
    };

    private static readonly string[] SELECTION_NAMES = [..SELECTIONS.Keys];

    private static readonly string SYSTEM_PROMPT_INSTRUCTIONS =
        $"""
        Use `read_result` to look into a stored result, i.e., one which has an ID such as `r1`. Never guess an entry you do not see, and never present a rounded entry as the exact one.
        - To compute with a stored result, pass its ID to the tool which computes. You do not need to read it for that.
        - Ask for what you need instead of reading everything: `row` and `column` give a single row or column of a matrix, such as one eigenvector, `largest` and `smallest` give the {ResultPage.MAX_OUTERMOST_ENTRIES} outermost entries, `greater_than` and `less_than` those above or below a number, and `text` those which contain a text, such as `sqrt(2)` or the name of a variable. `match_count` counts all entries of the result which match.
        - An entry of a vector comes with its number `entry`, one of a matrix with its `row` and `column`, all counted from 1. `exact` is its exact form in plain syntax, and `decimal` its decimal with the `digits` returned, never more. The comparisons use the decimals.
        - A table has `columns` with a name and a type, and `rows`, each with its number `row` and its `cells` in the order of the `columns`, where null stands for a missing value. Whatever you look for in a table, you get whole rows, and `from` and `match_count` count rows. Only `find` with `column` returns the cells of that single column. `greater_than`, `less_than`, `largest`, and `smallest` compare the numbers of one column, which you name in the argument `column`. Name a column by its number or its exact name.
        - An `error` says that the result was computed numerically and is approximate: each decimal may be off by so much at most, and has fewer digits when no further ones are certain. 0 then stands for a number which may be 0, or as small as the error.
        - A `condition` says where the result holds, e.g., `not (a = 0 and b = 0)`; mention it.
        - `verification` says how the result was checked when it was computed: `proved` for all numbers for which it has a value, `passed`, when it was only checked numerically, `failed`, or `not_possible`. Never present a result with `failed` as correct, and say when the check was `not_possible`.
        - When `has_more` is true, `next` holds the arguments which read on. Pass them unchanged, and read on only as far as the request of the user needs it.
        """;

    public string ImplementationKey => ToolSelectionRules.READ_RESULT_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.READ_RESULT_TOOL_ID,
        ImplementationKey = ToolSelectionRules.READ_RESULT_TOOL_ID,

        // Only a chat stores results, see ChatCalculationResults:
        VisibleIn = new()
        {
            AllowedComponents = [Components.CHAT],
        },

        Activation = ToolActivation.CONTEXT,

        // Whatever the entries were computed from raised the chat to the confidence it needs:
        MinimumProviderConfidence = ConfidenceLevel.NONE,

        SystemPromptInstructions = SYSTEM_PROMPT_INSTRUCTIONS,
        Function = new()
        {
            Name = ToolSelectionRules.READ_RESULT_TOOL_ID,
            DescriptionForLLM = "Look into a stored calculation result of this chat, which has an ID such as r1: read its exact entries and all of their digits, a single row or column of them, search them, or find the largest or smallest ones. Of a stored table, read and find rows in the same way.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredString(ID_ARGUMENT, "The ID of the stored result, e.g., r1.")
                .RequiredEnum(FIND_ARGUMENT, $"Which entries to return. all returns every entry, row and column those of the row or column with the number in the value, text those whose exact form or decimal contains the value, greater_than and less_than those above or below the value, and largest and smallest the {ResultPage.MAX_OUTERMOST_ENTRIES} outermost ones. Of a table, whole rows are returned, except for column.", SELECTION_NAMES)
                .RequiredString(VALUE_ARGUMENT, "For row and column, the number of the row or column, counted from 1, e.g., 3; a column of a table may also be named by its exact name. For text, the text to look for, where spaces make no difference. For greater_than and less_than, a decimal number such as 2.5 or -1e-3, and no formula. For everything else, an empty string.")
                .RequiredInteger(FROM_ARGUMENT, "The entry to begin with, counted from 1, for a matrix row by row, and for a table the row. Entries before it are left out. Pass 1 to begin with the first one.")
                .OptionalString(COLUMN_ARGUMENT, "Only for a table, and only for text, greater_than, less_than, largest, and smallest: the number or the exact name of the column to look at. A text of digits only is always a number. Text looks at every column without it, and the others need it.")
                .Build(),
        },
    };

    /// <inheritdoc />
    /// <remarks>
    /// Stays out of the request when nothing is stored and nothing can be. The function itself never names the results,
    /// so that a new one leaves the beginning of the next request as it was.
    /// </remarks>
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(ToolSelectionRules.TOOLS_STORING_RESULTS.Any(context.MayOffer) || context.ChatThread.FindCalculationResults().Count > 0 ? definition.Function : null);

    public string Icon => AppIcons.TOOL_READ_RESULT;

    // The file may come from a chat which somebody imported:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    // The results lie in the folder of the chat:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Read Stored Result");

    public string GetDescription() => TA("Lets the AI look into long results of calculations, which AI Studio stores with your chat: read their exact entries, search them, and find the largest or smallest ones.");

    /// <inheritdoc />
    /// <remarks>
    /// Opens the file as well, since one which is missing or cannot be read is a reason to refuse the call.
    /// </remarks>
    public async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments, context.CalculationResults);
        await using var reader = await StoredResultArguments.OpenAsync(request.Result, context.CalculationResults!, token);
        return DescribeRequest(FindColumn(request, reader.Header));
    }

    /// <summary>
    /// Says which entries a call is about to read, for the user who confirms it.
    /// </summary>
    /// <param name="request">The call, as ReadRequest read it.</param>
    internal static ToolCallDescription DescribeRequest(ReadResultRequest request)
    {
        var result = ToolCallValue.Of(request.Result.Id);
        List<ToolCallSentence> sentences =
        [
            request.Selection switch
            {
                ResultEntrySelection.ROW => new(TB("The AI wants to read row {0} of the stored result '{1}'."), [ToolCallValue.Of(request.Value), result]),
                ResultEntrySelection.COLUMN => new(TB("The AI wants to read column {0} of the stored result '{1}'."), [ToolCallValue.Of(request.Value), result]),
                _ when request.IsTable => DescribeTableRequest(request, result),
                ResultEntrySelection.TEXT => new(TB("The AI wants to find the entries of the stored result '{0}' which contain '{1}'."), [result, ToolCallValue.Of(request.Value)]),
                ResultEntrySelection.GREATER_THAN => new(TB("The AI wants to find the entries of the stored result '{0}' which are greater than '{1}'."), [result, ToolCallValue.Of(request.Value)]),
                ResultEntrySelection.LESS_THAN => new(TB("The AI wants to find the entries of the stored result '{0}' which are less than '{1}'."), [result, ToolCallValue.Of(request.Value)]),
                ResultEntrySelection.LARGEST => new(TB("The AI wants to find the largest entries of the stored result '{0}'."), [result]),
                ResultEntrySelection.SMALLEST => new(TB("The AI wants to find the smallest entries of the stored result '{0}'."), [result]),
                _ => new ToolCallSentence(TB("The AI wants to read the entries of the stored result '{0}'."), [result]),
            }
        ];

        if (request.From > 1)
            sentences.Add(new(request.IsTable ? TB("The AI wants to begin with row {0}.") : TB("The AI wants to begin with entry {0}."), [ToolCallValue.Of(request.From)]));

        return new(sentences);
    }

    /// <summary>
    /// Says which rows of a table a call is about to read.
    /// </summary>
    private static ToolCallSentence DescribeTableRequest(ReadResultRequest request, ToolCallValue result)
    {
        var column = ToolCallValue.Of(request.ColumnText ?? string.Empty);
        return request.Selection switch
        {
            ResultEntrySelection.TEXT when request.ColumnText is null => new(TB("The AI wants to find the rows of the stored result '{0}' which contain '{1}'."), [result, ToolCallValue.Of(request.Value)]),
            ResultEntrySelection.TEXT => new(TB("The AI wants to find the rows of the stored result '{0}' which contain '{1}' in the column '{2}'."), [result, ToolCallValue.Of(request.Value), column]),
            ResultEntrySelection.GREATER_THAN => new(TB("The AI wants to find the rows of the stored result '{0}' with a number greater than '{1}' in the column '{2}'."), [result, ToolCallValue.Of(request.Value), column]),
            ResultEntrySelection.LESS_THAN => new(TB("The AI wants to find the rows of the stored result '{0}' with a number less than '{1}' in the column '{2}'."), [result, ToolCallValue.Of(request.Value), column]),
            ResultEntrySelection.LARGEST => new(TB("The AI wants to find the rows of the stored result '{0}' with the largest numbers in the column '{1}'."), [result, column]),
            ResultEntrySelection.SMALLEST => new(TB("The AI wants to find the rows of the stored result '{0}' with the smallest numbers in the column '{1}'."), [result, column]),
            _ => new(TB("The AI wants to read the rows of the stored result '{0}'."), [result]),
        };
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments, context.CalculationResults);
        var store = context.CalculationResults!;
        await using var reader = await StoredResultArguments.OpenAsync(request.Result, store, token);
        var header = reader.Header;
        request = FindColumn(request, header);
        var page = new ResultPage(request);
        try
        {
            var rowNumber = request.FirstRow - 1;
            if (rowNumber > 0)
                await reader.SeekAsync(request.FirstRow, token);

            await foreach (var row in reader.ReadRowsAsync(token))
            {
                rowNumber++;
                foreach (var entry in EntriesOf(request, row, rowNumber))
                    page.Add(entry);

                if (page.IsDecidedAfter(rowNumber))
                    break;
            }

            page.Complete();
        }
        catch (CalculationResultException exception)
        {
            throw StoredResultArguments.Refuse(request.Result, store, exception);
        }

        var columns = FindReturnedColumns(request, header);
        var tableColumns = header.TableColumns;
        string[] texts =
        [
            header.Name, header.Tool, header.Operation, header.Condition ?? string.Empty,
            ..columns.Select(column => tableColumns[column - 1].Name),
            ..page.Entries.SelectMany(entry => entry.Texts).Select(text => text ?? string.Empty),
        ];

        var filtered = new Queue<string>(await StoredResultTexts.SanitizeAsync(texts, request.Result, guardService, context.PromptInjectionScope));
        return new() { JsonContent = ToJson(request, header, columns, page, filtered) };
    }

    /// <summary>
    /// Takes a row of the file apart into its values, or keeps it as a whole when it is one of a table.
    /// </summary>
    private static IEnumerable<ResultEntry> EntriesOf(ReadResultRequest request, CalculationResultRow row, int rowNumber)
    {
        if (row.Cells is { } cells && request.IsTable)
        {
            IReadOnlyList<string?> searchedCells = request.Column is { } searchedColumn ? [cells[searchedColumn - 1]] : cells;
            yield return new ResultTableRow(request.Selection is ResultEntrySelection.COLUMN ? searchedCells : cells, searchedCells, rowNumber);
            yield break;
        }

        var columnCount = request.Result.ColumnCount;
        for (var column = 1; column <= columnCount; column++)
            yield return new ResultValue(request.Result.Kind, row, (rowNumber - 1) * columnCount + column, rowNumber, column);
    }

    /// <summary>
    /// The numbers of the columns of a table whose cells the answer holds, from 1; none for any other result.
    /// </summary>
    private static IReadOnlyList<int> FindReturnedColumns(ReadResultRequest request, CalculationResultHeader header)
    {
        if (!request.IsTable)
            return [];

        return request is { Selection: ResultEntrySelection.COLUMN, Column: { } column } ? [column] : [..Enumerable.Range(1, header.ColumnCount)];
    }

    /// <summary>
    /// Reads the arguments, and refuses a value which the selection does not use, or which it cannot compare with.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>What the call asks for. There is a store when this returns.</returns>
    internal static ReadResultRequest ReadRequest(JsonElement arguments, CalculationResultStore? store)
    {
        var id = ToolArgumentReader.ReadRequiredString(arguments, ID_ARGUMENT);
        var selectionName = ToolArgumentReader.ReadRequiredChoice(arguments, FIND_ARGUMENT, SELECTION_NAMES);
        var value = ToolArgumentReader.ReadRequiredText(arguments, VALUE_ARGUMENT).Trim();
        var from = ToolArgumentReader.ReadRequiredPositiveInt(arguments, FROM_ARGUMENT);

        if (!CalculationResultId.TryGetNumber(id, out _))
            throw new ArgumentException($"Argument '{ID_ARGUMENT}' must be the ID of a stored result, such as r1, but was '{id.Shorten(MAX_SHOWN_ID_LENGTH)}'. {StoredResultArguments.DescribeResults(store)}");

        var result = StoredResultArguments.Find(id, $"Argument '{ID_ARGUMENT}'", store);
        if (value.Length > MAX_VALUE_LENGTH)
            throw new ArgumentException($"Argument '{VALUE_ARGUMENT}' has {value.Length} characters, but at most {MAX_VALUE_LENGTH} are read.");

        var selection = SELECTIONS[selectionName];
        var request = new ReadResultRequest(result, selection, value, null, from) { ColumnText = ToolArgumentReader.ReadOptionalLine(arguments, COLUMN_ARGUMENT, MAX_VALUE_LENGTH, "when the stored result is no table") };
        if (from > request.EntryCount)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{FROM_ARGUMENT}' is {from}, but the stored result {result.DescriptionForModel} has {request.EntryCount} {(request.IsTable ? "rows" : "entries")} only."));

        CheckColumnArgument(request, selectionName);
        switch (selection)
        {
            case ResultEntrySelection.ROW:
                return request with { Row = ReadLine(result, selectionName, result.RowCount, value) };

            case ResultEntrySelection.COLUMN when request.IsTable:
                return value.Length > 0
                    ? request with { ColumnText = value }
                    : throw new ArgumentException($"Argument '{VALUE_ARGUMENT}' must be the number or the name of a column when '{FIND_ARGUMENT}' is '{selectionName}', but was ''.");

            case ResultEntrySelection.COLUMN:
                return request with { Column = ReadLine(result, selectionName, result.ColumnCount, value) };

            case ResultEntrySelection.TEXT:
                return value.Length > 0
                    ? request
                    : throw new ArgumentException($"Argument '{VALUE_ARGUMENT}' is empty, but '{FIND_ARGUMENT}' is '{selectionName}', which looks for that text.");

            case ResultEntrySelection.GREATER_THAN or ResultEntrySelection.LESS_THAN:
                return MathFormatting.TryReadDecimal(value, out var number)
                    ? request with { Number = number }
                    : throw new ArgumentException($"Argument '{VALUE_ARGUMENT}' must be a decimal number, such as 2.5 or -1e-3, when '{FIND_ARGUMENT}' is '{selectionName}', but was '{value}'.");

            default:
                return value.Length == 0
                    ? request
                    : throw new ArgumentException($"Argument '{VALUE_ARGUMENT}' must be an empty string when '{FIND_ARGUMENT}' is '{selectionName}', but was '{value}'.");
        }
    }

    /// <summary>
    /// Refuses a column where none belongs, and a comparison of a table without one.
    /// </summary>
    private static void CheckColumnArgument(ReadResultRequest request, string selectionName)
    {
        if (request.ColumnText is null)
        {
            if (request is { IsTable: true, ComparesNumbers: true })
                throw new ArgumentException($"Argument '{COLUMN_ARGUMENT}' is missing, but '{FIND_ARGUMENT}' is '{selectionName}', which compares the numbers of a single column of the stored result {request.Result.DescriptionForModel}.");

            return;
        }

        if (!request.IsTable)
            throw new ArgumentException($"Argument '{COLUMN_ARGUMENT}' is '{request.ColumnText}', but the stored result {request.Result.DescriptionForModel} is no table.");

        if (!request.ComparesNumbers && request.Selection is not ResultEntrySelection.TEXT)
            throw new ArgumentException($"Argument '{COLUMN_ARGUMENT}' is '{request.ColumnText}', but '{FIND_ARGUMENT}' is '{selectionName}', which does not use it.");
    }

    /// <summary>
    /// Finds the column of a table which the call names by its number or its name.
    /// </summary>
    /// <remarks>
    /// Only the file knows the names. A refusal repeats what the model wrote and never a name of the file, which could say
    /// anything and passes the filter only with the answer.
    /// </remarks>
    /// <param name="request">The call, as ReadRequest read it.</param>
    /// <param name="header">What the file says about the result.</param>
    /// <returns>The call with the number of the column; the same call when it names none.</returns>
    /// <exception cref="ArgumentException">There is no such column, there are several of this name, or it holds no numbers to compare.</exception>
    private static ReadResultRequest FindColumn(ReadResultRequest request, CalculationResultHeader header)
    {
        if (request.ColumnText is not { } text)
            return request;

        var refusal = $"Argument '{(request.Selection is ResultEntrySelection.COLUMN ? VALUE_ARGUMENT : COLUMN_ARGUMENT)}' is '{text}'";
        var columns = header.TableColumns;
        List<int> numbers = text.All(char.IsAsciiDigit)
            ? int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= columns.Count ? [number] : []
            : [..Enumerable.Range(1, columns.Count).Where(column => columns[column - 1].Name.Trim().Equals(text, StringComparison.Ordinal))];

        return numbers.Count switch
        {
            0 when text.All(char.IsAsciiDigit) => throw new ArgumentException($"{refusal}, which counts as a number, but the columns of the stored result {request.Result.DescriptionForModel} have the numbers 1 to {columns.Count}."),
            0 => throw new ArgumentException($"{refusal}, but no column of the stored result {request.Result.DescriptionForModel} has exactly this name."),
            > 1 => throw new ArgumentException($"{refusal}, but several columns of the stored result {request.Result.DescriptionForModel} have this name, those with the numbers {string.Join(", ", numbers)}."),
            _ when request.ComparesNumbers && columns[numbers[0] - 1].Type is not TableColumnType.NUMBER => throw new ArgumentException($"{refusal}, but this column of the stored result {request.Result.DescriptionForModel} holds no numbers to compare."),
            _ => request with { Column = numbers[0] },
        };
    }

    /// <summary>
    /// Reads the number of a row or a column.
    /// </summary>
    private static int ReadLine(StoredCalculationResult result, string selectionName, int count, string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var line) || line == 0)
            throw new ArgumentException($"Argument '{VALUE_ARGUMENT}' must be the number of a {selectionName}, counted from 1, when '{FIND_ARGUMENT}' is '{selectionName}', but was '{value}'.");

        return line <= count
            ? line
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{VALUE_ARGUMENT}' is {line}, but the stored result {result.DescriptionForModel} has {count} {selectionName}{(count == 1 ? string.Empty : "s")} only."));
    }

    /// <summary>
    /// Writes the answer for the model.
    /// </summary>
    /// <param name="request">What the call asked for.</param>
    /// <param name="header">What the file says about the result.</param>
    /// <param name="columns">The numbers of the columns of a table which the answer holds.</param>
    /// <param name="page">The entries to return.</param>
    /// <param name="filtered">The filtered texts in the order in which ExecuteAsync listed them.</param>
    private static JsonObject ToJson(ReadResultRequest request, CalculationResultHeader header, IReadOnlyList<int> columns, ResultPage page, Queue<string> filtered)
    {
        var json = new JsonObject
        {
            [ID_ARGUMENT] = request.Result.Id,
            ["kind"] = header.Kind switch
            {
                CalculationResultKind.MATRIX => "matrix",
                CalculationResultKind.TABLE => "table",
                _ => "vector",
            },
        };

        if (header.Kind is CalculationResultKind.VECTOR)
            json["entry_count"] = header.RowCount;
        else
        {
            json["row_count"] = header.RowCount;
            json["column_count"] = header.ColumnCount;
        }

        json["name"] = filtered.Dequeue();
        json["computed_by"] = filtered.Dequeue();
        json["operation"] = filtered.Dequeue();

        var condition = filtered.Dequeue();
        if (condition.Length > 0)
            json["condition"] = condition;

        // Never the text of the file, which could say anything:
        json["verification"] = header.Verification.ResultName;
        if (header.Digits is not null)
            json["digits"] = header.Digits;

        if (header.Error is { } error)
            json["error"] = NumericalDecimals.FormatError(error);

        if (request.Selection is ResultEntrySelection.TEXT or ResultEntrySelection.GREATER_THAN or ResultEntrySelection.LESS_THAN)
            json["match_count"] = page.MatchCount;

        if (request.IsTable)
        {
            var tableColumns = header.TableColumns;
            json["columns"] = new JsonArray([..columns.Select(column => new JsonObject { ["column"] = column, ["name"] = filtered.Dequeue(), ["type"] = CalculationResultColumn.NameOf(tableColumns[column - 1].Type) })]);
        }

        json[request.IsTable ? "rows" : "entries"] = new JsonArray([..page.Entries.Select(entry => entry.ToJson([..entry.Texts.Select(_ => filtered.Dequeue())]))]);
        json["has_more"] = page.NextPosition is not null;
        if (page.NextPosition is { } nextPosition)
        {
            var next = new JsonObject
            {
                [ID_ARGUMENT] = request.Result.Id,
                [FIND_ARGUMENT] = SELECTIONS.First(pair => pair.Value == request.Selection).Key,
                [VALUE_ARGUMENT] = request.Value,
                [FROM_ARGUMENT] = nextPosition,
            };

            if (request.ColumnText is not null && request.Selection is not ResultEntrySelection.COLUMN)
                next[COLUMN_ARGUMENT] = request.ColumnText;

            json["next"] = next;
        }

        List<string> issues = [];
        if (header.FullRowCount is { } fullRowCount)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"The table had {fullRowCount} rows when it was computed, and only the first {header.RowCount} of them were stored."));

        if (page.IncomparableCount > 0)
            issues.Add(DescribeIncomparable(request, page.IncomparableCount));

        if (header is { Digits: null, Error: null } && page.Entries.Any(entry => entry is ResultValue { Decimal: not null }))
            issues.Add("It is not known how far these decimals may be off.");

        if (page.IsShortened)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"The answer holds {page.Entries.Count} of these {(request.IsTable ? "rows" : "entries")} only, since they are very long."));

        if (issues.Count > 0)
            json["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);

        return json;
    }

    /// <summary>
    /// Says how many entries a comparison left out, since they have no number.
    /// </summary>
    private static string DescribeIncomparable(ReadResultRequest request, int count) => count switch
    {
        1 when request.IsTable => "1 row has no number in this column, and was not compared.",
        _ when request.IsTable => string.Create(CultureInfo.InvariantCulture, $"{count} rows have no number in this column, and were not compared."),
        1 => "1 entry has no real decimal, e.g., because of a variable, and was not compared.",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} entries have no real decimal, e.g., because of a variable, and were not compared."),
    };
}