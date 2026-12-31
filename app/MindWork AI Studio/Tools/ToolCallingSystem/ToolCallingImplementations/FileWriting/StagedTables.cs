using AIStudio.Tools.FileWriting;
using AIStudio.Tools.OpenXml;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Writes a table into a file whose size shows only once the table is complete.
/// </summary>
internal static class StagedTables
{
    private const int BUFFER_SIZE = 64 * 1024;

    /// <summary>
    /// Has the table come about in the temporary folder of AI Studio, and writes it to its place then.
    /// </summary>
    /// <param name="write">Writes the whole table. It runs apart from the caller, since it may take a while.</param>
    /// <param name="mode">What to do when the file exists. Rows are never added to it this way.</param>
    /// <param name="target">The file.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="confirmedRequirement">What the user confirmed, see ToolExecutionContext.ConfirmedRequirement.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The file was not written.</exception>
    public static async Task<FileWriteOutcome> WriteAsync(Action<Stream> write, FileWriteMode mode, FileWriteTarget target, FileWritingAccess access, ToolApprovalRequirement confirmedRequirement, ILogger logger, CancellationToken token)
    {
        using var document = StagedDocument.Create(Path.GetExtension(target.PhysicalPath), logger);
        try
        {
            await Task.Run(() =>
            {
                using var file = new FileStream(document.FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BUFFER_SIZE);
                write(file);
            }, token);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The message of the system would tell the model a full path:
            logger.LogError(exception, "Could not create the table '{FilePath}' for the AI.", target.PhysicalPath);
            throw FileWritingRefusals.TableNotCreated(target);
        }

        return await FileWriter.WriteAsync(access, target, mode, confirmedRequirement, document.FilePath, logger, token);
    }
}