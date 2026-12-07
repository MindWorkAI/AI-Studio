namespace Build.Tools;

/// <summary>
/// Tells the failures of a download or an upload which another attempt may get past, and describes them in one line.
/// </summary>
public static class TransferFailures
{
    /// <summary>
    /// Whether another attempt may succeed where an attempt failed with the given exception.
    /// </summary>
    /// <remarks>
    /// A broken connection, a timeout, or a file which arrived damaged may go away on the next attempt. A failure
    /// which every attempt would run into, such as an unknown address, has to end the command right away instead.
    /// </remarks>
    /// <param name="exception">The exception the attempt failed with.</param>
    /// <returns>True, when the transfer is worth another attempt.</returns>
    public static bool IsTransient(Exception exception) => exception is HttpRequestException or OperationCanceledException or TimeoutException or IOException or InvalidDataException;

    /// <summary>
    /// Describes why an attempt failed, in one line.
    /// </summary>
    /// <remarks>
    /// The innermost exception names the actual cause, such as the socket error behind an HttpRequestException
    /// or the timeout behind a canceled connection attempt, while the outer one often names the host.
    /// </remarks>
    /// <param name="exception">The exception the attempt failed with.</param>
    /// <returns>The reason of the failure.</returns>
    public static string Describe(Exception exception)
    {
        var innermost = exception.GetBaseException();
        if (innermost == exception || exception is OperationCanceledException)
            return innermost.Message;

        return $"{exception.Message} {innermost.Message}";
    }
}