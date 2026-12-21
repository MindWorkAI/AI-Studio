using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.DocumentSegments.Word;

/// <summary>
/// Words in a formatting other than the most common one of their surroundings, e.g., a word in bold. The
/// writer gives the new words within the pair this formatting.
/// </summary>
/// <param name="Format">The properties of the runs of these words.</param>
internal sealed record WordFormatPair(W.RunProperties? Format) : WordPair;