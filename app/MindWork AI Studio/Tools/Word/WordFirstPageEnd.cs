using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Where the first page of a document with a section of its own for the first page ends, see WordSections.EndFirstPage.
/// </summary>
/// <param name="LastSection">The properties of the section which the body ends with.</param>
/// <param name="NextPageStart">The index of the first block of the next page in the content; its count when everything fits on the first page.</param>
internal readonly record struct WordFirstPageEnd(W.SectionProperties LastSection, int NextPageStart);