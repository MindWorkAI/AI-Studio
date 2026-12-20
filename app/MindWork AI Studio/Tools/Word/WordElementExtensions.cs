using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Finds what a block of a Word document holds itself, and reads the switches and kinds of its elements.
/// </summary>
internal static class WordElementExtensions
{
    /// <param name="element">The element, e.g., a paragraph.</param>
    extension(OpenXmlElement element)
    {
        /// <summary>
        /// Returns the elements of a kind within an element, in the order of the document, apart from those
        /// in text boxes, which float elsewhere, and from the older markup Word reads only when it
        /// understands no newer one.
        /// </summary>
        /// <typeparam name="T">The kind of the elements.</typeparam>
        /// <returns>The elements.</returns>
        public IEnumerable<T> OwnDescendants<T>() where T : OpenXmlElement
        {
            foreach (var child in element.ChildElements)
            {
                if (child is W.TextBoxContent or AlternateContentFallback)
                    continue;

                if (child is T match)
                    yield return match;

                foreach (var descendant in child.OwnDescendants<T>())
                    yield return descendant;
            }
        }

        /// <summary>
        /// Inserts a child before the first child which the schema wants after it, or at the end.
        /// </summary>
        /// <remarks>
        /// The schema of Office documents fixes the order of the children of many elements, e.g., of the
        /// properties of a section or of the numbering, and Word refuses a file which mixes it up.
        /// </remarks>
        /// <param name="child">The child to insert.</param>
        /// <param name="isFollower">Whether the schema wants a child after the new one.</param>
        public void InsertBeforeFirst(OpenXmlElement child, Func<OpenXmlElement, bool> isFollower)
        {
            if (element.ChildElements.FirstOrDefault(isFollower) is { } follower)
                element.InsertBefore(child, follower);
            else
                element.Append(child);
        }
    }

    /// <param name="element">A switch, e.g., whether a section has a first page of its own; null when the properties state none.</param>
    extension(W.OnOffType? element)
    {
        /// <summary>
        /// Whether the switch is on: a switch which the properties state is on unless its value says off.
        /// </summary>
        public bool IsOn => element is not null && element.Val?.Value is not false;
    }

    /// <param name="reference">The reference of a section to a header or footer.</param>
    extension(W.HeaderFooterReferenceType reference)
    {
        /// <summary>
        /// The pages of the section which show the header or footer: "default", "first", or "even". A reference which
        /// states none is the default one.
        /// </summary>
        public string PageType => reference.Type?.InnerText ?? "default";
    }

    /// <param name="style">A style of the document.</param>
    extension(W.Style style)
    {
        /// <summary>
        /// The kind of the style: "paragraph", "character", "table", or "numbering". A style which states none is a
        /// paragraph style.
        /// </summary>
        public string StyleType => style.Type?.InnerText ?? "paragraph";
    }
}