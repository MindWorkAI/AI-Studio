namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Says that a stored calculation result cannot be used.
/// </summary>
/// <remarks>
/// Its message is for the log. Whoever tells the model or the user about it words the issue itself.
/// </remarks>
/// <param name="issue">Why the result cannot be used.</param>
/// <param name="message">What went wrong, for the log.</param>
/// <param name="innerException">The error which was met while reading the file, if any.</param>
public sealed class CalculationResultException(CalculationResultIssue issue, string message, Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>
    /// Why the result cannot be used.
    /// </summary>
    public CalculationResultIssue Issue => issue;
}