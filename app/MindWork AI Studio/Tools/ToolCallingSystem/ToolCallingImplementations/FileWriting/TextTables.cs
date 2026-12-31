using System.Text.Json.Nodes;

using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Writes a table into a CSV or TSV file: a new one, or one which has the same columns already.
/// </summary>
/// <remarks>
/// A new file gets the separator which the spreadsheets of the language of AI Studio expect. A file which exists keeps its
/// own, and its header has to name the columns of the new rows: a row under the wrong columns would be worse than none.
/// </remarks>
internal static class TextTables
{
    /// <summary>
    /// How much of a file is read to find its header.
    /// </summary>
    private const int MAX_HEADER_CHARACTERS = 256 * 1024;

    /// <summary>
    /// What the model learns about the format of a file which was written.
    /// </summary>
    /// <param name="format">The format.</param>
    public static JsonObject DescribeFormat(TableTextFormat format) => new()
    {
        ["separator"] = format.Separator is TableTextFormat.TAB ? "tab" : format.Separator.ToString(),
        ["decimal_mark"] = format.DecimalMark.ToString(),
    };

    /// <summary>
    /// Finds out how a table goes into its file.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="mode">What to do when the file exists.</param>
    /// <param name="target">The file.</param>
    /// <param name="isTabSeparated">Whether it is a TSV file.</param>
    /// <param name="ietfTag">The IETF tag of the language whose spreadsheets shall read the file.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The call adds to a file which cannot be read, or which holds no text in UTF-8.</exception>
    public static async Task<TextTablePlan> PlanAsync(ComputedTable table, FileWriteMode mode, FileWriteTarget target, bool isTabSeparated, string ietfTag, FileWritingAccess access, ILogger logger, CancellationToken token)
    {
        var format = TableTextFormat.ForNewFile(isTabSeparated, ietfTag);
        var followedBytes = mode is FileWriteMode.APPEND && new FileInfo(target.PhysicalPath) is { Exists: true } file ? file.Length : 0;
        var beginning = followedBytes > 0 ? await ReadBeginningAsync(target, access, logger, token) : string.Empty;
        if (beginning.Length == 0)
            return Plan(format, withHeader: true, otherColumns: null);

        // The separator a new file would get comes first, since a header with a single name fits any of them:
        var headers = CsvWriter.SEPARATORS_OF_SPREADSHEETS
            .OrderByDescending(separator => separator == format.Separator)
            .Select(separator => CsvHeader.Read(beginning, separator))
            .ToList();

        var isCut = beginning.Length == MAX_HEADER_CHARACTERS;
        var header = headers.Find(header => header.Matches(table.Table.Columns) && (header.RowEnd is not null || !isCut));
        if (header is null)
            return Plan(format, withHeader: false, headers.MaxBy(otherHeader => otherHeader.Names.Count)!.Names);

        return Plan(TableTextFormat.Of(header.Separator, header.RowEnd ?? CsvWriter.ROW_END, ietfTag), withHeader: false, otherColumns: null);

        TextTablePlan Plan(TableTextFormat planFormat, bool withHeader, IReadOnlyList<string>? otherColumns)
        {
            var encoding = TextFileFormat.Of(target).Encoding;
            var text = planFormat.Write(table, withHeader);
            var bytes = encoding.GetByteCount(text.Guarded) + (followedBytes > 0 ? 0 : encoding.Preamble.Length);
            return new(target, planFormat, text, bytes, followedBytes, otherColumns);
        }
    }

    private static async Task<string> ReadBeginningAsync(FileWriteTarget target, FileWritingAccess access, ILogger logger, CancellationToken token)
    {
        try
        {
            return await ExistingText.ReadBeginningAsync(target, MAX_HEADER_CHARACTERS, token);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not read the header of the table '{FilePath}' for the AI.", target.PhysicalPath);
            throw FileWritingRefusals.NotWritable(target, access.LinuxPackageType);
        }
    }

    /// <summary>
    /// Writes the table.
    /// </summary>
    /// <param name="plan">How it goes into the file. Its columns have to be those of the file.</param>
    /// <param name="mode">What to do when the file exists.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="confirmedRequirement">What the user confirmed, see ToolExecutionContext.ConfirmedRequirement.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The file was not written.</exception>
    public static Task<FileWriteOutcome> WriteAsync(TextTablePlan plan, FileWriteMode mode, FileWritingAccess access, ToolApprovalRequirement confirmedRequirement, ILogger logger, CancellationToken token) =>
        FileWriter.WriteAsync(access, plan.Target, mode, confirmedRequirement, plan.Bytes, async (filePlan, stream, writeToken) =>
        {
            // The header was read before the writer took the lock of the file, which may have changed in between:
            if (mode is FileWriteMode.APPEND && filePlan.PreviousBytes != plan.FollowedBytes)
                throw FileWritingRefusals.NotConfirmed(plan.Target);

            var text = plan.Text.Guarded;
            if (plan.FollowedBytes > 0)
            {
                var end = await ExistingText.CopyAsync(filePlan, isTable: true, stream, writeToken);
                if (end.IsWithinQuotes(plan.Format.Separator))
                    throw FileWritingRefusals.UnclosedField(plan.Target);

                text = end.Continue(plan.Text, plan.Format.RowEnd);
            }

            // The byte order mark goes only to the beginning of the file:
            await using var writer = new StreamWriter(stream, TextFileFormat.Of(plan.Target).Encoding, leaveOpen: true);
            await writer.WriteAsync(text.AsMemory(), writeToken);
        }, logger, token);
}