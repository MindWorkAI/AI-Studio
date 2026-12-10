namespace AIStudio.Tools.Web;

/// <summary>
/// The files a document from the web is downloaded to while the runtime reads its text.
/// </summary>
/// <remarks>
/// The runtime reads documents from disk only. A document therefore lands in a file of its own for
/// as long as its text is read, and is deleted right after, whether reading succeeded or not. The
/// download streams into the file, so the document never sits in memory as a whole.<br/><br/>
/// The names are random and carry no extension: the runtime logs the path it reads, and the name of
/// a document may say more than it should. Without an extension, the runtime decides the format by
/// the content alone, which is the one thing a server cannot get wrong.<br/><br/>
/// The files lie in the temporary folder of AI Studio, see TemporaryFiles. Whatever a crash left
/// behind is deleted when AI Studio starts again.
/// </remarks>
internal static class WebDocumentFiles
{
    /// <summary>
    /// Makes up the path of a file for one document.
    /// </summary>
    /// <returns>The path, where no file exists yet.</returns>
    /// <exception cref="InvalidOperationException">AI Studio has not set its temporary folder yet.</exception>
    public static string CreatePath() => TemporaryFiles.GetFilePath(string.Empty);

    /// <summary>
    /// Deletes the file of one document, should it exist.
    /// </summary>
    /// <param name="path">The path from CreatePath.</param>
    /// <param name="logger">The logger, for a file which cannot be deleted. The next start deletes it.</param>
    public static void Delete(string path, ILogger logger)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "The temporary file '{Path}' of a web document could not be deleted. It is deleted on the next start.", path);
        }
    }
}