using System.Text;
using System.Xml;
using System.Xml.XPath;

using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// The value a content control of a Word document is bound to: a node of the core or extended document properties,
/// or of a custom XML part.
/// </summary>
/// <remarks>
/// Word shows the value of the store in every control bound to it, also in headers and on the cover page, and writes
/// it into the controls whenever it opens the document. So an export writes the store first, then every control of
/// the binding. A binding whose store or node is missing would show an empty value in Word, so an export removes it.
/// </remarks>
internal sealed class WordBoundValue
{
    /// <summary>
    /// The ID under which Word binds to the core document properties, e.g., the title.
    /// </summary>
    private const string CORE_PROPERTIES_STORE = "{6C3C8BC8-F283-45AE-878A-BAB7291924A1}";

    /// <summary>
    /// The ID under which Word binds to the extended document properties, e.g., the company.
    /// </summary>
    private const string EXTENDED_PROPERTIES_STORE = "{6668398D-A668-4E3E-A5EB-62B293D839F1}";

    private const string NAMESPACE_DECLARATION = "xmlns:";

    private readonly OpenXmlPart part;
    private readonly XmlDocument xml;
    private readonly XmlNode node;

    private WordBoundValue(OpenXmlPart part, XmlDocument xml, XmlNode node)
    {
        this.part = part;
        this.xml = xml;
        this.node = node;
    }

    /// <summary>
    /// Finds the value a binding points to.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="binding">The binding of a content control.</param>
    /// <returns>The value; null when its store or its node is missing, or the binding cannot be read.</returns>
    public static WordBoundValue? Find(WordprocessingDocument document, W.DataBinding binding)
    {
        if (binding.XPath?.Value is not { Length: > 0 } path || StoreOf(document, binding.StoreItemId?.Value) is not { } part)
            return null;

        try
        {
            var xml = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
            using (var stream = part.GetStream(FileMode.Open, FileAccess.Read))
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                xml.Load(reader);

            var namespaces = new XmlNamespaceManager(xml.NameTable);
            foreach (var mapping in PrefixMappingsOf(binding.PrefixMappings?.Value ?? string.Empty))
                namespaces.AddNamespace(mapping.Prefix, mapping.Uri);

            return xml.SelectSingleNode(path, namespaces) is { } node ? new WordBoundValue(part, xml, node) : null;
        }
        catch (Exception exception) when (exception is XmlException or XPathException or ArgumentException)
        {
            // A store which is no XML, or a path which names an unknown prefix, binds to nothing which Word could show:
            return null;
        }
    }

    /// <summary>
    /// Writes the value into its store.
    /// </summary>
    /// <param name="value">The value, e.g., a text, a date as Word stores it, or "true".</param>
    public void Write(string value)
    {
        this.node.InnerText = value;
        using var stream = this.part.GetStream(FileMode.Create, FileAccess.Write);
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
        this.xml.Save(writer);
    }

    /// <summary>
    /// Returns the part which holds a store, by its ID.
    /// </summary>
    private static OpenXmlPart? StoreOf(WordprocessingDocument document, string? storeItemId)
    {
        if (string.IsNullOrWhiteSpace(storeItemId))
            return null;

        if (string.Equals(storeItemId, CORE_PROPERTIES_STORE, StringComparison.OrdinalIgnoreCase))
            return document.CoreFilePropertiesPart;

        if (string.Equals(storeItemId, EXTENDED_PROPERTIES_STORE, StringComparison.OrdinalIgnoreCase))
            return document.ExtendedFilePropertiesPart;

        return document.MainDocumentPart?.CustomXmlParts.FirstOrDefault(candidate => string.Equals(candidate.CustomXmlPropertiesPart?.DataStoreItem?.ItemId?.Value, storeItemId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Reads the namespaces of a binding, e.g., <c>xmlns:ns0='http://purl.org/dc/elements/1.1/'</c>.
    /// </summary>
    private static IEnumerable<WordNamespaceMapping> PrefixMappingsOf(string mappings)
    {
        var index = 0;
        while ((index = mappings.IndexOf(NAMESPACE_DECLARATION, index, StringComparison.Ordinal)) >= 0)
        {
            var equals = mappings.IndexOf('=', index);
            if (equals < 0 || equals + 1 >= mappings.Length)
                yield break;

            var quote = mappings[equals + 1];
            var end = quote is '\'' or '"' ? mappings.IndexOf(quote, equals + 2) : -1;
            if (end < 0)
                yield break;

            yield return new WordNamespaceMapping(mappings[(index + NAMESPACE_DECLARATION.Length)..equals].Trim(), mappings[(equals + 2)..end]);
            index = end + 1;
        }
    }

    /// <summary>
    /// A namespace of a binding.
    /// </summary>
    private readonly record struct WordNamespaceMapping(string Prefix, string Uri);
}