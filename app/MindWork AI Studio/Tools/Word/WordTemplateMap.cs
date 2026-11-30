using DocumentFormat.OpenXml;

namespace AIStudio.Tools.Word;

/// <summary>
/// Where the slots and blocks of the outline of a Word template lie in one opened document.
/// </summary>
/// <remarks>
/// The map belongs to the document it was read from: reading the same file again, e.g., for editing, gives the same
/// IDs, but elements of that other document.
/// </remarks>
/// <param name="Slots">The slots, by their IDs.</param>
/// <param name="Blocks">The blocks of the body, in their order, also those the outline leaves out.</param>
/// <param name="References">The fields which repeat the text of a bookmark, e.g., REF fields in the headers, by the name of the bookmark.</param>
internal sealed record WordTemplateMap(IReadOnlyDictionary<string, WordSlotHandle> Slots, IReadOnlyList<OpenXmlElement> Blocks, IReadOnlyDictionary<string, IReadOnlyList<WordField>> References)
{
    /// <summary>
    /// The fingerprint of each slot, by the ID of the slot, which tells whether a stored analysis still fits the file.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fingerprints => this.Slots.ToDictionary(pair => pair.Key, pair => pair.Value.Fingerprint, StringComparer.Ordinal);
}