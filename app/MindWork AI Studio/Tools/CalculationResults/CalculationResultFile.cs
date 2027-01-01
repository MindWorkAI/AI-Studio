using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The file of a calculation result: JSON which people can read, and which is written and read row by row.
/// </summary>
/// <remarks>
/// The file is one JSON object. The properties of the header come first, one per line, then the property "data" with the
/// rows, again one per line:
/// <code>
/// {
///   "version": 1,
///   "id": "r1",
///   ...
///   "data": [
///     {"exact":["sqrt(2)"],"decimals":["1.4142135623731"]},
///     {"exact":["1/3"],"decimals":["0.333333333333333"]}
///   ]
/// }
/// </code>
/// These lines are a part of the format: they let AI Studio read a result without ever holding more than one row, in .NET
/// as well as in Rust. A file which somebody formatted anew is still JSON, but AI Studio does not read it anymore.
/// </remarks>
public static class CalculationResultFile
{
    /// <summary>
    /// The version of the format this version of AI Studio writes, and the newest one it reads.
    /// </summary>
    public const int VERSION = 1;

    /// <summary>
    /// The line which ends the header and begins the rows.
    /// </summary>
    internal const string DATA_LINE = "\"data\": [";

    /// <summary>
    /// The line which ends the rows.
    /// </summary>
    internal const string END_OF_DATA_LINE = "]";

    private const string ROW_INDENT = "    ";

    internal const string EXTENSION = ".json";

    /// <summary>
    /// The options of the header, with one line for each property.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder is fine here, because nothing embeds these files into HTML.
    /// </remarks>
    internal static readonly JsonSerializerOptions HEADER_OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = CalculationResultJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// The options of a row, which takes a single line.
    /// </summary>
    internal static readonly JsonSerializerOptions ROW_OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = CalculationResultJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// The name of the file which holds the result with a number.
    /// </summary>
    /// <param name="number">The number of the result, see CalculationResultId.</param>
    /// <returns>The name with its extension.</returns>
    public static string NameOf(ulong number) => $"{CalculationResultId.Of(number)}{EXTENSION}";

    /// <summary>
    /// Reads the number of a result out of the name of its file.
    /// </summary>
    /// <param name="path">The path or the name of the file.</param>
    /// <param name="number">The number.</param>
    /// <returns>False when the file is not named like one of a result.</returns>
    public static bool TryGetNumber(string path, out ulong number)
    {
        number = 0;
        return Path.GetExtension(path) is EXTENSION && CalculationResultId.TryGetNumber(Path.GetFileNameWithoutExtension(path), out number);
    }

    /// <summary>
    /// Writes a result, unless its file would get too large.
    /// </summary>
    /// <param name="path">The file to write, which replaces one of the same name. Its directory has to exist.</param>
    /// <param name="header">The header. Its version is set here.</param>
    /// <param name="rows">The rows, as many as the header says. Each is written before the next one is asked for.</param>
    /// <param name="maxBytes">The most bytes the file may have, never more than CalculationResultLimits.MAX_FILE_BYTES.</param>
    /// <param name="logger">Hears about a temporary file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>False when the file would be larger; nothing is left of it then.</returns>
    /// <exception cref="InvalidOperationException">The rows do not fit the header, or a text is too long, which is a mistake of the caller.</exception>
    public static Task<bool> WriteAsync(string path, CalculationResultHeader header, IEnumerable<CalculationResultRow> rows, long maxBytes, ILogger logger, CancellationToken token) => AtomicFile.WriteOrDiscardAsync(path, async (stream, writeToken) =>
    {
        if (!HasPossibleTexts(header))
            throw new InvalidOperationException($"The header of a calculation result has a text with more than {CalculationResultLimits.MAX_TEXT_LENGTH} characters.");

        // Without the brace and the line break which end the object, so that the rows can follow as its last property:
        var headerText = JsonSerializer.Serialize(header with { Version = VERSION }, HEADER_OPTIONS);
        long size = await WriteTextAsync(stream, $"{headerText[..^2]},\n  {DATA_LINE}", writeToken);

        var rowCount = 0;
        foreach (var row in rows)
        {
            if (!Fits(row, header))
                throw new InvalidOperationException($"The row {rowCount + 1} of a calculation result has no values, not as many as the result has columns, or one which is too long.");

            size += await WriteTextAsync(stream, $"{(rowCount is 0 ? string.Empty : ",")}\n{ROW_INDENT}{JsonSerializer.Serialize(row, ROW_OPTIONS)}", writeToken);
            rowCount++;

            if (size > maxBytes)
                return false;
        }

        if (rowCount != header.RowCount)
            throw new InvalidOperationException($"A calculation result has {rowCount} rows, but its header says {header.RowCount}.");

        size += await WriteTextAsync(stream, $"\n  {END_OF_DATA_LINE}\n}}", writeToken);
        return size <= maxBytes;
    }, token, logger: logger);

    /// <summary>
    /// Whether no text of a header is longer than CalculationResultLimits.MAX_TEXT_LENGTH.
    /// </summary>
    internal static bool HasPossibleTexts(CalculationResultHeader header) =>
        ArePossible([header.Id, header.Name, header.Tool, header.Operation, header.Condition, header.VerificationName])
        && (header.Columns ?? []).All(column => ArePossible([column?.Name, column?.TypeName, column?.Format]));

    /// <summary>
    /// Whether a row has the values of its kind of result, one for each column, and none which is longer than CalculationResultLimits.MAX_TEXT_LENGTH.
    /// </summary>
    internal static bool Fits(CalculationResultRow row, CalculationResultHeader header)
    {
        return (header.Kind is CalculationResultKind.TABLE ? row.Cells is not null : row.Exact is not null || row.Decimals is not null)
               && AreMissingOrFit(row.Exact)
               && AreMissingOrFit(row.Decimals)
               && AreMissingOrFit(row.Cells);

        bool AreMissingOrFit(List<string?>? values) => values is null || values.Count == header.ColumnCount && ArePossible(values);
    }

    private static bool ArePossible(IReadOnlyList<string?> texts) => texts.All(text => text is null || text.Length <= CalculationResultLimits.MAX_TEXT_LENGTH);

    private static async Task<int> WriteTextAsync(Stream stream, string text, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await stream.WriteAsync(bytes, token);
        return bytes.Length;
    }
}