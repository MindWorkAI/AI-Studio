using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Where a slot of the outline of a Word template lies in the document, so that an export can fill it.
/// </summary>
/// <param name="Slot">The slot, as the outline states it.</param>
/// <param name="Fingerprint">What the slot looks like in the template; it tells whether a stored analysis still fits the file.</param>
/// <param name="Elements">The elements of the slot: the content controls, the beginnings of the fields, the start of the bookmark, the cell, the content of the text box, or the paragraphs of a frame or of a paragraph slot.</param>
/// <param name="Fields">The fields of the slot; empty for a slot without fields.</param>
/// <param name="Paragraphs">The paragraphs the slot covers; empty for a slot within a paragraph.</param>
/// <param name="BookmarkEnd">The end of the bookmark of a bookmark slot; null for any other slot.</param>
/// <param name="Marker">Where a placeholder lies in the plain text of the runs of its paragraph, see WordRunText; null for any other slot.</param>
internal sealed record WordSlotHandle(WordOutlineSlot Slot, string Fingerprint, IReadOnlyList<OpenXmlElement> Elements, IReadOnlyList<WordField> Fields, IReadOnlyList<W.Paragraph> Paragraphs, W.BookmarkEnd? BookmarkEnd, PlaceholderMarker? Marker = null);