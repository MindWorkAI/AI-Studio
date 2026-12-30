using System.Globalization;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.Media;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Makes the sources and passages of a file which the Files tools hand to the AI, so that the user can read below an
/// answer what the AI received from the file, and open the file where each passage is.
/// </summary>
/// <remarks>
/// The list of sources keeps one entry per file, however many parts the AI read or found in it, see
/// SourceExtensions.MergeSources. Its passages name where each part is, and the title of the source names them all, see
/// SourcePassageExtensions.NamePassagesInTitles, e.g., "~/Report.pdf (Pages 11–13, 33)". How a passage names its place,
/// see FilePartPlaces.
/// </remarks>
internal static class FilePassages
{
    /// <summary>
    /// The address of a file, at a page for a PDF file: the only format which the runtime opens at a page.
    /// </summary>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="firstUnit">The first unit of what the AI received, or null when it is not known.</param>
    /// <returns>The address, which never reaches the model, see ToolCallHistoryNote.</returns>
    public static string AddressOf(string fullPath, FileFacts facts, int? firstUnit)
    {
        var address = SourceExtensions.CreateFileSourceUrl(fullPath);
        return facts is { Format: "pdf", Unit: FileReadUnit.PAGE } && firstUnit is { } firstPage
            ? $"{address}#page={firstPage.ToString(CultureInfo.InvariantCulture)}"
            : address;
    }

    /// <summary>
    /// The source of a file, titled with its path as the model read it, after the prompt injection filter.
    /// </summary>
    /// <param name="shownPath">The path of the file as the model read it.</param>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="firstUnit">The first unit of what the AI received, or null when it is not known.</param>
    /// <returns>The source.</returns>
    public static Source SourceOf(string shownPath, string fullPath, FileFacts facts, int? firstUnit) => new(shownPath, AddressOf(fullPath, facts, firstUnit), SourceOrigin.TOOL);

    /// <summary>
    /// Makes the passage of a range of units, or of a file without units.
    /// </summary>
    /// <param name="shownPath">The path of the file as the model read it.</param>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="range">The range of units the text comes from, or null when the file has no units.</param>
    /// <param name="text">The text as the model received it, for the rows of a workbook with their formulas behind it.</param>
    /// <returns>The passage.</returns>
    public static SourcePassage PassageOf(string shownPath, string fullPath, FileFacts facts, FilePartRange? range, string text)
    {
        var passage = new SourcePassage
        {
            SourceUrl = AddressOf(fullPath, facts, range?.From),
            DataSourceName = shownPath,
            Path = fullPath,
            Category = RetrievalContentCategory.TEXT,
            Type = RetrievalContentType.TEXT_DOCUMENT,
            Text = text,
        };

        //
        // A recording is read by its transcript, a file which the user never sees, so its lines would point nowhere, as for
        // the passages of a data source, see DataSourceLocalRetrievalService.LocatePassage:
        //
        if (PersistentMediaTranscript.IsMediaPath(fullPath))
            return passage with
            {
                Category = FileTypes.IsAllowedPath(fullPath, FileTypes.VIDEO) ? RetrievalContentCategory.VIDEO : RetrievalContentCategory.AUDIO,
                Type = RetrievalContentType.TEXT_TRANSCRIPT,
            };

        return passage.At(facts, range);
    }

    /// <summary>
    /// Makes the passage of an image, which holds the description the AI received instead of the image.
    /// </summary>
    /// <param name="shownPath">The path of the image as the model read it.</param>
    /// <param name="fullPath">The full path of the image.</param>
    /// <param name="description">The description, with everything the model received.</param>
    /// <returns>The passage.</returns>
    public static SourcePassage PassageOfImage(string shownPath, string fullPath, string description) => new()
    {
        SourceUrl = SourceExtensions.CreateFileSourceUrl(fullPath),
        DataSourceName = shownPath,
        Path = fullPath,
        Category = RetrievalContentCategory.IMAGE,
        Type = RetrievalContentType.NOT_SPECIFIED,
        Text = description,
    };
}