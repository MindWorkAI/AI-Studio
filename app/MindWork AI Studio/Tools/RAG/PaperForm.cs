namespace AIStudio.Tools.RAG;

/// <summary>
/// The form in which the AI read the full text of a scientific paper.
/// </summary>
/// <remarks>
/// Both forms hold the same paper, but people cite the pages of the PDF file, which the web version does not have. So the
/// user sees below the answer which one it was.
/// </remarks>
public enum PaperForm
{
    /// <summary>
    /// The form is not known, or the text is not the full text of a paper.
    /// </summary>
    NONE,

    /// <summary>
    /// The paper as a web page, whose places are its sections.
    /// </summary>
    WEB_VERSION,

    /// <summary>
    /// The PDF file, whose places are its pages.
    /// </summary>
    PDF_FILE,
}