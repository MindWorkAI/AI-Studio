using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Reads the file of a calculation result: the header first, then one row after the other.
/// </summary>
/// <remarks>
/// It takes the file for what a stranger may have changed, since a chat which somebody imports brings its results along:
/// it reads no file above CalculationResultLimits.MAX_FILE_BYTES, and refuses one whose rows do not fit the header. What
/// the values say, it does not check.
/// </remarks>
public sealed class CalculationResultReader : IAsyncDisposable
{
    private const int BUFFER_SIZE = 16_384;

    private readonly StreamReader reader;

    private int readRows;

    private bool isAtEnd;

    private CalculationResultReader(StreamReader reader, CalculationResultHeader header)
    {
        this.reader = reader;
        this.Header = header;
    }

    /// <summary>
    /// What the file says about the result.
    /// </summary>
    public CalculationResultHeader Header { get; }

    /// <summary>
    /// Opens the file of a result and reads its header.
    /// </summary>
    /// <remarks>
    /// While the file is open, others may still move or delete it, e.g., when its chat is stored meanwhile.
    /// </remarks>
    /// <param name="path">The path of the file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The reader, which the caller disposes.</returns>
    /// <exception cref="CalculationResultException">The file is missing, cannot be read, or comes from a newer version of AI Studio.</exception>
    public static async Task<CalculationResultReader> OpenAsync(string path, CancellationToken token)
    {
        StreamReader? reader = null;
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
            reader = new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false, BUFFER_SIZE);
            if (stream.Length > CalculationResultLimits.MAX_FILE_BYTES)
                throw Unreadable($"The file has {stream.Length} bytes, more than a calculation result may have.");

            var result = new CalculationResultReader(reader, await ReadHeaderAsync(reader, token));
            reader = null;
            return result;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new CalculationResultException(CalculationResultIssue.MISSING, "The file of a calculation result is missing.", exception);
        }
        catch (Exception exception) when (IsReadError(exception))
        {
            throw Unreadable("The file of a calculation result cannot be read.", exception);
        }
        finally
        {
            reader?.Dispose();
        }
    }

    /// <summary>
    /// Reads the rows which were not read yet.
    /// </summary>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The rows in their order.</returns>
    /// <exception cref="CalculationResultException">The file does not hold what AI Studio wrote.</exception>
    public async IAsyncEnumerable<CalculationResultRow> ReadRowsAsync([EnumeratorCancellation] CancellationToken token = default)
    {
        while (await this.ReadRowAsync(token) is { } row)
            yield return row;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        this.reader.Dispose();
        return ValueTask.CompletedTask;
    }

    private static async Task<CalculationResultHeader> ReadHeaderAsync(StreamReader reader, CancellationToken token)
    {
        var headerText = new StringBuilder();
        while (await reader.ReadLineAsync(token) is { } line)
        {
            if (line.AsSpan().Trim() is not CalculationResultFile.DATA_LINE)
            {
                headerText.Append(line).Append('\n');
                continue;
            }

            // The comma behind the last property leads to the rows, which the header does not know:
            var properties = headerText.ToString().TrimEnd().TrimEnd(',');
            var header = JsonSerializer.Deserialize<CalculationResultHeader>($"{properties}}}", CalculationResultFile.HEADER_OPTIONS);
            return Check(header);
        }

        throw Unreadable("The file of a calculation result has no rows.");
    }

    private static CalculationResultHeader Check(CalculationResultHeader? header)
    {
        if (header is null or { Version: < 1 })
            throw Unreadable("The file of a calculation result does not say which version it has.");

        if (header.Version > CalculationResultFile.VERSION)
            throw new CalculationResultException(CalculationResultIssue.FROM_NEWER_VERSION, $"The file of a calculation result has the version {header.Version}, but only {CalculationResultFile.VERSION} is known.");

        // A new kind needs no new version. Its name stays out of the message, since the file may come from a stranger:
        if (header.Kind is CalculationResultKind.UNKNOWN)
            throw new CalculationResultException(CalculationResultIssue.FROM_NEWER_VERSION, "The file of a calculation result names a kind which is not known.");

        if (header.Kind is CalculationResultKind.NONE || header.RowCount < 1 || header.ColumnCount < 1 || header is { Kind: CalculationResultKind.VECTOR, ColumnCount: not 1 })
            throw Unreadable($"The file of a calculation result says that it is of the kind {header.Kind} with {header.RowCount} rows and {header.ColumnCount} columns.");

        if (header.Kind is CalculationResultKind.TABLE && header.Columns?.Count != header.ColumnCount)
            throw Unreadable("The file of a calculation result does not name as many columns of its table as it says that there are.");

        if (header.FullRowCount <= header.RowCount)
            throw Unreadable($"The file of a calculation result has {header.RowCount} rows, but says that there were {header.FullRowCount} before it left some of them out.");

        if (header.Error is { } error && (error < 0 || !double.IsFinite(error)))
            throw Unreadable("The file of a calculation result says that its decimals are off by less than nothing, or by any number.");

        if (!CalculationResultFile.HasPossibleTexts(header))
            throw Unreadable("The header in the file of a calculation result has a text which is longer than AI Studio writes one.");

        return header;
    }

    private async Task<CalculationResultRow?> ReadRowAsync(CancellationToken token)
    {
        if (this.isAtEnd)
            return null;

        try
        {
            var line = (await this.reader.ReadLineAsync(token))?.Trim();
            if (line is null)
                throw Unreadable("The file of a calculation result ends within its rows.");

            if (line is CalculationResultFile.END_OF_DATA_LINE)
            {
                if (this.readRows != this.Header.RowCount)
                    throw Unreadable($"The file of a calculation result has {this.readRows} rows, but says that it has {this.Header.RowCount}.");

                this.isAtEnd = true;
                return null;
            }

            var row = JsonSerializer.Deserialize<CalculationResultRow>(line.TrimEnd(','), CalculationResultFile.ROW_OPTIONS);
            this.readRows++;
            return row is not null && this.readRows <= this.Header.RowCount && CalculationResultFile.Fits(row, this.Header)
                ? row
                : throw Unreadable($"The row {this.readRows} in the file of a calculation result does not fit what the file says about the result.");
        }
        catch (Exception exception) when (IsReadError(exception))
        {
            throw Unreadable("The rows in the file of a calculation result cannot be read.", exception);
        }
    }

    private static bool IsReadError(Exception exception) => exception is IOException or UnauthorizedAccessException or JsonException or DecoderFallbackException;

    private static CalculationResultException Unreadable(string message, Exception? innerException = null) => new(CalculationResultIssue.UNREADABLE, message, innerException);
}