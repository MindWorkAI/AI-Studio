using System.Text;

namespace AIStudio.Tools.Web;

/// <summary>
/// Reads an HTTP response body as text, without trusting what it claims about its size.
/// </summary>
public static class HttpContentReader
{
    private const int CHUNK_SIZE = 8192;

    /// <summary>
    /// Reads the body as text, refusing anything beyond the given limit.
    /// </summary>
    /// <remarks>
    /// The declared content length is checked first, and the actual bytes are counted while
    /// reading — a server may understate the length or omit it entirely. Counting happens after
    /// decompression, so a small compressed body that expands into a large one is caught too.
    /// </remarks>
    /// <param name="content">The response body.</param>
    /// <param name="maxResponseBytes">The most that may be read.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The body as text, decoded by its declared charset or UTF-8.</returns>
    /// <exception cref="HttpRequestException">The body exceeds the limit.</exception>
    public static async Task<string> ReadAsStringWithLimitAsync(HttpContent content, int maxResponseBytes, CancellationToken token)
    {
        var bytes = await ReadAsBytesWithLimitAsync(content, maxResponseBytes, token);
        return (TryGetContentEncoding(content) ?? Encoding.UTF8).GetString(bytes);
    }

    /// <summary>
    /// Reads the body as bytes, refusing anything beyond the given limit.
    /// </summary>
    /// <remarks>
    /// Counted the same way as ReadAsStringWithLimitAsync. The body sits in memory as a whole, so this is for small ones,
    /// such as a picture.
    /// </remarks>
    /// <param name="content">The response body.</param>
    /// <param name="maxResponseBytes">The most that may be read.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The body.</returns>
    /// <exception cref="HttpRequestException">The body exceeds the limit.</exception>
    public static async Task<byte[]> ReadAsBytesWithLimitAsync(HttpContent content, long maxResponseBytes, CancellationToken token)
    {
        if (content.Headers.ContentLength is { } contentLength && contentLength > maxResponseBytes)
            throw CreateTooLargeException(maxResponseBytes);

        await using var stream = await content.ReadAsStreamAsync(token);
        await using var buffer = new MemoryStream();
        var chunk = new byte[CHUNK_SIZE];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, token);
            if (read is 0)
                break;

            if (buffer.Length + read > maxResponseBytes)
                throw CreateTooLargeException(maxResponseBytes);

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Streams the body into a new file, refusing anything beyond the given limit.
    /// </summary>
    /// <remarks>
    /// Counted the same way as ReadAsStringWithLimitAsync, but the bytes go to the disk as they
    /// arrive, so a document never sits in memory as a whole. A body beyond the limit leaves a
    /// partial file behind, which the caller deletes along with every other.<br/><br/>
    /// With a longest pause, each read gets that much time, so a download takes as long as its data keeps arriving.
    /// </remarks>
    /// <param name="content">The response body.</param>
    /// <param name="path">The file to create. It must not exist yet.</param>
    /// <param name="maxResponseBytes">The most that may be read.</param>
    /// <param name="maxPause">The longest pause in the data, or null when only the token limits the time.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="WebDocumentUnreadableException">The body exceeds the limit. Not an HttpRequestException, because a document too large is an expected outcome rather than a failure of the request.</exception>
    /// <exception cref="WebPageTimeoutException">No data arrived for longer than the longest pause.</exception>
    public static async Task CopyToFileWithLimitAsync(HttpContent content, string path, long maxResponseBytes, TimeSpan? maxPause, CancellationToken token)
    {
        if (content.Headers.ContentLength is { } contentLength && contentLength > maxResponseBytes)
            throw new WebDocumentUnreadableException($"The document is too large. Maximum allowed size is {maxResponseBytes} bytes.");

        using var pauseCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using var stream = await content.ReadAsStreamAsync(token);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, CHUNK_SIZE, useAsync: true);
        var chunk = new byte[CHUNK_SIZE];
        long written = 0;
        while (true)
        {
            int read;
            try
            {
                if (maxPause is { } pause)
                    pauseCts.CancelAfter(pause);

                read = await stream.ReadAsync(chunk, pauseCts.Token);
            }
            catch (OperationCanceledException) when (maxPause is { } pause && !token.IsCancellationRequested)
            {
                throw new WebPageTimeoutException($"Downloading the document stopped, because no data arrived for {pause.TotalSeconds:0} seconds.");
            }

            if (read is 0)
                break;

            written += read;
            if (written > maxResponseBytes)
                throw new WebDocumentUnreadableException($"The document is too large. Maximum allowed size is {maxResponseBytes} bytes.");

            await file.WriteAsync(chunk.AsMemory(0, read), token);
        }
    }

    /// <summary>
    /// Refuses a body beyond the limit, with an error which code can tell from a failed connection.
    /// </summary>
    private static HttpRequestException CreateTooLargeException(long maxResponseBytes) => new(HttpRequestError.ConfigurationLimitExceeded, $"The response body is too large. Maximum allowed size is {maxResponseBytes} bytes.");

    private static Encoding? TryGetContentEncoding(HttpContent content)
    {
        var charset = content.Headers.ContentType?.CharSet?.Trim();
        if (string.IsNullOrWhiteSpace(charset))
            return null;

        try
        {
            return Encoding.GetEncoding(charset.Trim('"'));
        }
        catch
        {
            // An unknown or malformed charset is not worth failing the request over; the caller
            // falls back to UTF-8, which is what such a server almost always meant.
            return null;
        }
    }
}