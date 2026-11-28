using DocumentFormat.OpenXml;

namespace AIStudio.Tools.DocumentSegments.Word;

/// <summary>
/// An element which encloses runs, e.g., a link, a content control, or an insertion of the change tracking.
/// The writer creates it anew around the new words, with the attributes and properties of the original.
/// </summary>
/// <param name="Container">The original element.</param>
internal sealed record WordContainerPair(OpenXmlElement Container) : WordPair;