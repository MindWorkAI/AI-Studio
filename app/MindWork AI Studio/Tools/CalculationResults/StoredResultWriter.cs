using System.Text;

using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Writes a stored result as a file for a spreadsheet, the same way for the user who exports it and for the AI which saves it.
/// </summary>
/// <remarks>
/// It waits for the disk while it reads the result and writes the file: never call it on the thread which renders the window.
/// </remarks>
internal static class StoredResultWriter
{
    private const string DEFAULT_NAME_OF_DECIMALS = "Decimal numbers";

    private const string DEFAULT_NAME_OF_EXACT_VALUES = "Exact values";

    /// <summary>
    /// How many characters of a CSV or TSV file come together before they go into the file.
    /// </summary>
    private const int BLOCK_CHARACTERS = 65_536;

    /// <summary>
    /// How many rows tell how wide the columns of an Excel file have to be. The rows of a large result take a while to read.
    /// </summary>
    private const int MEASURED_ROWS = 1_000;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(StoredResultWriter).Namespace, nameof(StoredResultWriter));

    /// <summary>
    /// The sheets of an Excel file: the decimals, which a spreadsheet computes with, and the exact values, when there are both.
    /// </summary>
    /// <param name="content">The result, which has to fit into an Excel file, see StoredResultContent.FitsIntoWorkbook.</param>
    /// <param name="targetPath">The path of the file, whose name a single sheet takes.</param>
    public static IReadOnlyList<WorkbookSheet> SheetsOf(StoredResultContent content, string targetPath)
    {
        var decimals = new StoredResultRows(content, isExact: false, forWorkbook: true);
        if (!content.HasBothForms)
            return [new(WorkbookSheetName.OfFile(targetPath), decimals) { MeasuredRowCount = MEASURED_ROWS }];

        var nameOfDecimals = TB("Decimal numbers");
        var nameOfExactValues = TB("Exact values");
        if (!WorkbookSheetName.IsValid(nameOfDecimals) || !WorkbookSheetName.IsValid(nameOfExactValues) || nameOfDecimals.Equals(nameOfExactValues, StringComparison.OrdinalIgnoreCase))
        {
            nameOfDecimals = DEFAULT_NAME_OF_DECIMALS;
            nameOfExactValues = DEFAULT_NAME_OF_EXACT_VALUES;
        }

        return
        [
            new(nameOfDecimals, decimals) { MeasuredRowCount = MEASURED_ROWS },
            new(nameOfExactValues, new StoredResultRows(content, isExact: true, forWorkbook: true)) { MeasuredRowCount = MEASURED_ROWS },
        ];
    }

    /// <summary>
    /// Writes an Excel file.
    /// </summary>
    /// <param name="stream">Where it goes.</param>
    /// <param name="sheets">Its sheets, see SheetsOf.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="CalculationResultException">The file of the result is missing, or it does not hold what AI Studio wrote.</exception>
    public static void WriteWorkbook(Stream stream, IReadOnlyList<WorkbookSheet> sheets, CancellationToken token) => WorkbookWriter.Write(stream, sheets, string.Empty, DateTime.UtcNow, token);

    /// <summary>
    /// Writes a CSV or TSV file, which holds the decimals. Only where a decimal is missing, the exact value takes its place.
    /// </summary>
    /// <param name="stream">Where it goes.</param>
    /// <param name="content">The result, which may be of any size.</param>
    /// <param name="format">What separates the columns and the decimals.</param>
    /// <param name="encoding">The encoding of the file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="CalculationResultException">The file of the result is missing, or it does not hold what AI Studio wrote.</exception>
    public static void WriteText(Stream stream, StoredResultContent content, TableTextFormat format, Encoding encoding, CancellationToken token)
    {
        using var writer = new StreamWriter(stream, encoding, leaveOpen: true);
        format.WriteFile(writer, new StoredResultRows(content, isExact: false, forWorkbook: false), BLOCK_CHARACTERS, token);
    }
}