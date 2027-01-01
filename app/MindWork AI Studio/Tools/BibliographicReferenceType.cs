namespace AIStudio.Tools;

/// <summary>
/// What the source of a bibliographic reference is.
/// </summary>
/// <remarks>
/// It describes what the address of the source leads to, which is what the AI found or read, not any other version of the
/// same work.
/// </remarks>
public enum BibliographicReferenceType
{
    /// <summary>
    /// Nobody said so, or only a newer version of AI Studio knows the type.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// A version which the authors published themselves, such as at arXiv, even when a journal published the work as well.
    /// </summary>
    PREPRINT,
}