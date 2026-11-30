using System.Collections.ObjectModel;

using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml.Packaging;

namespace AIStudio.Tools.Word;

/// <summary>
/// Creates a Word document from a template and a Markdown text.
/// </summary>
/// <remarks>
/// The writer edits a PackageSkeleton of the template, which holds only its XML. The skeleton then writes the document
/// into a StagedDocument, with the pictures of the template streamed through, and only the complete document is
/// streamed into the file the user chose, see TargetFile. Neither the template nor its pictures come into memory as a
/// whole on the way, nor into the temporary folder of the system, which lives in memory on many Linux systems. The XML
/// of the template does, as the DOM of the SDK, so a template whose XML would not fit into the memory of this computer
/// is refused before, see DocumentMemoryBudget.
/// </remarks>
internal static class WordDocumentFile
{
    /// <summary>
    /// Writes the Markdown into the skeleton of the template, and the document into the target.
    /// </summary>
    /// <remarks>
    /// Throws when the template cannot be read or is no Word document, and when the target cannot
    /// be written, e.g., because Word shows it; the caller decides what the user hears about it.
    /// </remarks>
    /// <param name="templatePath">The path of the template, a .docx or a .dotx.</param>
    /// <param name="targetPath">The path of the file the user chose. It may exist; the save dialog asked about overwriting it.</param>
    /// <param name="markdown">The Markdown text to write.</param>
    /// <param name="headingLevels">The heading levels of the Markdown which become the first heading
    /// level of the template, see MarkdownWordConverter.HeadingLevelsOf.</param>
    /// <param name="logger">Where to report a staged file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Whether the document was written; false when the template changed meanwhile, e.g., because Word saved it.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template would not fit into the memory of this computer.</exception>
    public static Task<bool> CreateAsync(string templatePath, string targetPath, string markdown, WordHeadingLevels headingLevels, ILogger logger, CancellationToken token) =>
        CreateAsync(templatePath, targetPath, markdown, headingLevels, MaxTemplateXmlSize, logger, token);

    /// <summary>
    /// Writes the Markdown into the skeleton of the template, and the document into the target, when the XML of the
    /// template takes no more than the given size.
    /// </summary>
    /// <param name="templatePath">The path of the template, a .docx or a .dotx.</param>
    /// <param name="targetPath">The path of the file the user chose. It may exist; the save dialog asked about overwriting it.</param>
    /// <param name="markdown">The Markdown text to write.</param>
    /// <param name="headingLevels">The heading levels of the Markdown which become the first heading level of the template.</param>
    /// <param name="maxXmlSize">The size of the largest XML of a template to write into, in bytes, see MaxTemplateXmlSize.</param>
    /// <param name="logger">Where to report a staged file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Whether the document was written; false when the template changed meanwhile, e.g., because Word saved it.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template is larger than maxXmlSize.</exception>
    public static async Task<bool> CreateAsync(string templatePath, string targetPath, string markdown, WordHeadingLevels headingLevels, long maxXmlSize, ILogger logger, CancellationToken token)
    {
        // The Open XML SDK works synchronously, so it runs off the thread of the UI, and so does every step through a whole file:
        using var skeleton = await Task.Run(() =>
        {
            PackageSkeleton.RefuseTooLargeXml(templatePath, maxXmlSize);
            return PackageSkeleton.Create(templatePath, ".docx", logger, token);
        }, token);
        using var document = StagedDocument.Create(".docx", logger);
        var isWritten = await Task.Run(() =>
        {
            using (var skeletonFile = skeleton.OpenForEditing())
                WordDocumentWriter.Write(skeletonFile, markdown, headingLevels);

            return skeleton.TryWriteDocument([], ReadOnlyDictionary<string, string>.Empty, document.FilePath, token);
        }, token);

        if (!isWritten)
            return false;

        await document.WriteIntoAsync(targetPath, token);
        return true;
    }

    /// <summary>
    /// Reads the outline of a Word template: the places an export may fill, the blocks of its body, and its sections.
    /// </summary>
    /// <remarks>
    /// Like the writer, the reader works on a PackageSkeleton of the template, which holds only its XML, and changes
    /// nothing. The document is closed when the method returns, so of the map, only the fingerprints are of use.
    /// </remarks>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The outline, and the map of the closed document.</returns>
    /// <exception cref="DocumentTooLargeException">When the XML of the template takes more memory than this computer can spare.</exception>
    public static async Task<WordTemplateReading> ReadOutlineAsync(string templatePath, ILogger logger, CancellationToken token)
    {
        // The Open XML SDK works synchronously, so it runs off the thread of the UI:
        using var skeleton = await Task.Run(() =>
        {
            PackageSkeleton.RefuseTooLargeXml(templatePath, MaxTemplateXmlSize);
            return PackageSkeleton.Create(templatePath, ".docx", logger, token);
        }, token);

        return await Task.Run(() =>
        {
            using var skeletonFile = skeleton.OpenForEditing();
            using var document = WordprocessingDocument.Open(skeletonFile, true, new OpenSettings { AutoSave = false });
            return WordTemplateOutlineReader.Read(document);
        }, token);
    }

    /// <summary>
    /// The size of the largest XML of a template which AI Studio writes into on this computer, in bytes, see
    /// PackageSkeleton.XmlSizeOf.
    /// </summary>
    public static long MaxTemplateXmlSize => DocumentMemoryBudget.MaxTextSize(DocumentMemoryBudget.OPEN_XML_MEMORY_FACTOR);
}