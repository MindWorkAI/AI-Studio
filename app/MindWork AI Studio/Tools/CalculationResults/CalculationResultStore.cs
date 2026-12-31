using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Stores calculation results in files and opens them again by their references.
/// </summary>
/// <remarks>
/// The tool calls of a conversation run one after the other, so nobody else takes a number meanwhile.
/// </remarks>
/// <param name="place">Where the results lie.</param>
/// <param name="logger">Hears about results which cannot be stored.</param>
/// <param name="maxFileBytes">The largest file of a single result. Only a test chooses another limit.</param>
/// <param name="maxBytesPerPlace">How much all results of the place may take up together. Only a test chooses another limit.</param>
public sealed class CalculationResultStore(ICalculationResultPlace place, ILogger logger, long maxFileBytes = CalculationResultLimits.MAX_FILE_BYTES, long maxBytesPerPlace = CalculationResultLimits.MAX_BYTES_PER_PLACE)
{
    /// <summary>
    /// The results which tools may compute with.
    /// </summary>
    /// <returns>The results, the oldest first.</returns>
    public IReadOnlyList<StoredCalculationResult> FindResults() => place.FindResults();

    /// <summary>
    /// Stores a result under a new ID.
    /// </summary>
    /// <remarks>
    /// A result which cannot be stored is no reason to lose the calculation: its tool tells the model the values, as it
    /// does wherever there is no store, and why the result was not stored. The store never deletes a result to make room,
    /// since an answer may still name it.
    /// </remarks>
    /// <param name="result">The result.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The reference, or why the result was not stored.</returns>
    /// <exception cref="InvalidOperationException">The result failed its check, which is a mistake of the caller: nobody should compute with it.</exception>
    public async Task<CalculationResultReceipt> StoreAsync(NewCalculationResult result, CancellationToken token)
    {
        if (result.Verification is SymbolicVerification.FAILED)
            throw new InvalidOperationException($"A calculation result of the tool '{result.ToolId}' failed its check and must not be stored.");

        if (result.Kind is CalculationResultKind.TABLE && result.ColumnCount > CalculationResultLimits.MAX_TABLE_COLUMNS)
        {
            logger.LogWarning("A table of the tool '{ToolId}' with {ColumnCount} columns is not stored, since it has too many of them.", result.ToolId, result.ColumnCount);
            return CalculationResultReceipt.NotStored(NotStoredReason.TOO_MANY_COLUMNS);
        }

        try
        {
            var highestNumber = this.FindHighestNumber();
            if (highestNumber is ulong.MaxValue)
            {
                logger.LogWarning("A calculation result cannot be stored, since there is no number left for it.");
                return CalculationResultReceipt.NotStored(NotStoredReason.NOT_WRITABLE);
            }

            // The number counts as used from now on, also when the file cannot be written:
            var number = highestNumber + 1;
            place.LastNumber = number;

            Directory.CreateDirectory(place.DirectoryForNewResults);
            var header = new CalculationResultHeader
            {
                Id = CalculationResultId.Of(number),
                Name = result.Name,
                Tool = result.ToolId,
                Operation = result.Operation,
                Created = DateTimeOffset.UtcNow,
                Kind = result.Kind,
                RowCount = result.RowCount,
                ColumnCount = result.ColumnCount,
                Columns = result.Columns is null ? null : [..result.Columns.Select(CalculationResultColumn.Of)],
                FullRowCount = result.FullRowCount,
                Digits = result.Digits,
                Error = result.Error,
                Condition = result.Condition,
                Verification = result.Verification,
            };

            var remainingBytes = maxBytesPerPlace - this.CountUsedBytes();
            if (!await CalculationResultFile.WriteAsync(Path.Join(place.DirectoryForNewResults, CalculationResultFile.NameOf(number)), header, result.Rows, Math.Min(maxFileBytes, remainingBytes), logger, token))
            {
                var reason = remainingBytes < maxFileBytes ? NotStoredReason.NO_ROOM_LEFT : NotStoredReason.TOO_LARGE;
                logger.LogWarning("A calculation result of the tool '{ToolId}' with {RowCount} rows and {ColumnCount} columns is not stored: {Reason}.", result.ToolId, result.RowCount, result.ColumnCount, reason);
                return CalculationResultReceipt.NotStored(reason);
            }

            return new(new()
            {
                Id = header.Id,
                ToolCallId = result.ToolCallId,
                Name = result.Name,
                ToolId = result.ToolId,
                Operation = result.Operation,
                Kind = result.Kind,
                RowCount = result.RowCount,
                ColumnCount = result.ColumnCount,
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "A calculation result of the tool '{ToolId}' cannot be stored.", result.ToolId);
            return CalculationResultReceipt.NotStored(NotStoredReason.NOT_WRITABLE);
        }
    }

    /// <summary>
    /// Opens a stored result to read its values.
    /// </summary>
    /// <param name="result">The reference of the result.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The reader, which the caller disposes.</returns>
    /// <exception cref="CalculationResultException">The file is missing, or it is not the one the reference names.</exception>
    public async Task<CalculationResultReader> OpenAsync(StoredCalculationResult result, CancellationToken token)
    {
        if (!CalculationResultId.TryGetNumber(result.Id, out var number))
            throw new CalculationResultException(CalculationResultIssue.MISSING, "The reference of a calculation result has no valid ID.");

        // The file may move on to the next folder at any time, when its chat is stored:
        foreach (var directory in place.Directories)
        {
            CalculationResultReader reader;
            try
            {
                reader = await CalculationResultReader.OpenAsync(Path.Join(directory, CalculationResultFile.NameOf(number)), token);
            }
            catch (CalculationResultException exception) when (exception.Issue is CalculationResultIssue.MISSING)
            {
                continue;
            }

            // Whoever checked the reference relies on the kind and the size it names:
            var header = reader.Header;
            if (header.Kind == result.Kind && header.RowCount == result.RowCount && header.ColumnCount == result.ColumnCount)
                return reader;

            await reader.DisposeAsync();
            throw new CalculationResultException(CalculationResultIssue.UNREADABLE, "The file of a calculation result holds another result than its reference says.");
        }

        throw new CalculationResultException(CalculationResultIssue.MISSING, "The file of a calculation result is missing.");
    }

    /// <summary>
    /// Counts what the files of all results take up, whether an answer still names them or not.
    /// </summary>
    private long CountUsedBytes() => place.Directories
        .Where(Directory.Exists)
        .SelectMany(directory => new DirectoryInfo(directory).EnumerateFiles())
        .Where(file => CalculationResultFile.TryGetNumber(file.Name, out _))
        .Sum(file => file.Length);

    /// <summary>
    /// Finds the highest number a result ever had.
    /// </summary>
    /// <remarks>
    /// The counter alone does not tell: a copy of a chat thread made with a with expression, which is still the same
    /// chat, counts on its own. The results and the files such a copy left behind do tell.
    /// </remarks>
    private ulong FindHighestNumber()
    {
        var highestNumber = place.LastNumber;
        foreach (var result in place.FindResults())
        {
            if (CalculationResultId.TryGetNumber(result.Id, out var number))
                highestNumber = Math.Max(highestNumber, number);
        }

        foreach (var directory in place.Directories.Where(Directory.Exists))
        {
            foreach (var path in Directory.EnumerateFiles(directory))
            {
                if (CalculationResultFile.TryGetNumber(path, out var number))
                    highestNumber = Math.Max(highestNumber, number);
            }
        }

        return highestNumber;
    }
}