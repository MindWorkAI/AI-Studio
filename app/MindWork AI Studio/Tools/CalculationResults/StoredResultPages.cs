namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Reads a stored result page by page, so that the user can look at any part of it.
/// </summary>
/// <remarks>
/// The file stays open until this is disposed. The chat can be stored meanwhile, which moves the file: whoever has it open
/// reads on. Only one page is read at a time, so a call waits until the one before it is done or was cancelled.
/// </remarks>
/// <param name="reader">The open file, which belongs to this from now on.</param>
internal sealed class StoredResultPages(CalculationResultReader reader) : IAsyncDisposable
{
    /// <summary>
    /// How many rows a page has at most.
    /// </summary>
    public const int ROWS_PER_PAGE = 50;

    private readonly SemaphoreSlim singleRead = new(1, 1);

    /// <summary>
    /// What the file says about the result.
    /// </summary>
    public CalculationResultHeader Header => reader.Header;

    /// <summary>
    /// Reads the page which begins with a row.
    /// </summary>
    /// <param name="firstRow">The number of the row, from 1 to the number of rows.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="CalculationResultException">The file does not hold what AI Studio wrote.</exception>
    public async Task<StoredResultPage> ReadAsync(int firstRow, CancellationToken token)
    {
        await this.singleRead.WaitAsync(token);
        try
        {
            await reader.SeekAsync(firstRow, token);
            List<CalculationResultRow> rows = [];
            await foreach (var row in reader.ReadRowsAsync(token))
            {
                rows.Add(row);
                if (rows.Count == ROWS_PER_PAGE)
                    break;
            }

            return new(firstRow, rows);
        }
        finally
        {
            this.singleRead.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // A read which goes on needs the file:
        await this.singleRead.WaitAsync();
        await reader.DisposeAsync();
        this.singleRead.Dispose();
    }
}