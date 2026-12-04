using System.Xml;

using DocumentFormat.OpenXml.Packaging;

using OP = DocumentFormat.OpenXml.CustomProperties;
using VT = DocumentFormat.OpenXml.VariantTypes;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the properties of a Word document, which DOCPROPERTY fields show: the built-in ones of the core and
/// extended properties, and custom ones.
/// </summary>
/// <remarks>
/// A DOCPROPERTY field of a property which the document lacks shows an error once Word updates it, so a property
/// which is neither built in nor present becomes a custom property. Content controls may be bound to the core and
/// extended properties as well, so both go into the copies which WordStores keeps for the whole fill.
/// </remarks>
internal static class WordDocumentProperties
{
    private const string CORE_NAMESPACE = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string DUBLIN_CORE_NAMESPACE = "http://purl.org/dc/elements/1.1/";
    private const string CORE_ROOT = "coreProperties";

    private const string EXTENDED_NAMESPACE = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private const string EXTENDED_ROOT = "Properties";
    private const string TEMPLATE = "Template";
    private const string MANAGER = "Manager";
    private const string COMPANY = "Company";

    /// <summary>
    /// The ID of the format of custom properties, which every custom property states.
    /// </summary>
    private const string CUSTOM_FORMAT_ID = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}";

    /// <summary>
    /// The smallest ID of a custom property; Word keeps the IDs 0 and 1 for itself.
    /// </summary>
    private const int FIRST_CUSTOM_ID = 2;

    /// <summary>
    /// The built-in properties of the core properties, by the names DOCPROPERTY fields use, with their element.
    /// </summary>
    private static readonly Dictionary<string, CoreElement> CORE = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = new CoreElement(DUBLIN_CORE_NAMESPACE, "dc", "title"),
        ["Subject"] = new CoreElement(DUBLIN_CORE_NAMESPACE, "dc", "subject"),
        ["Author"] = new CoreElement(DUBLIN_CORE_NAMESPACE, "dc", "creator"),
        ["Comments"] = new CoreElement(DUBLIN_CORE_NAMESPACE, "dc", "description"),
        ["Keywords"] = new CoreElement(CORE_NAMESPACE, "cp", "keywords"),
        ["Category"] = new CoreElement(CORE_NAMESPACE, "cp", "category"),
        ["ContentStatus"] = new CoreElement(CORE_NAMESPACE, "cp", "contentStatus"),
    };

    /// <summary>
    /// Writes a property of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="stores">The stores of the fill, which read each part once and write it at the end.</param>
    /// <param name="name">The name of the property, as DOCPROPERTY fields name it, e.g., "Title" or a custom name.</param>
    /// <param name="value">The value.</param>
    public static void Write(WordprocessingDocument document, WordStores stores, string name, string value)
    {
        if (CORE.TryGetValue(name, out var element))
        {
            WriteCore(document, stores, element, value);
            return;
        }

        if (string.Equals(name, MANAGER, StringComparison.OrdinalIgnoreCase))
        {
            WriteExtended(document, stores, MANAGER, [TEMPLATE], value);
            return;
        }

        if (string.Equals(name, COMPANY, StringComparison.OrdinalIgnoreCase))
        {
            WriteExtended(document, stores, COMPANY, [TEMPLATE, MANAGER], value);
            return;
        }

        WriteCustom(document, name, value);
    }

    private static void WriteCore(WordprocessingDocument document, WordStores stores, CoreElement element, string value)
    {
        var part = document.CoreFilePropertiesPart ?? document.AddCoreFilePropertiesPart();
        if (stores.XmlOf(part) is not { } xml)
            return;

        var root = xml.DocumentElement ?? xml.AppendChild(xml.CreateElement("cp", CORE_ROOT, CORE_NAMESPACE))!;
        var node = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(child => child.LocalName == element.LocalName && child.NamespaceURI == element.Namespace)
                   ?? (XmlElement)root.AppendChild(xml.CreateElement(element.Prefix, element.LocalName, element.Namespace))!;

        node.InnerText = value;
        stores.Changed(part);
    }

    /// <summary>
    /// Writes a property of the extended properties.
    /// </summary>
    /// <remarks>
    /// Word writes the elements of the extended properties in the order of their schema, so a new element follows
    /// only those which come before it there, e.g., the company follows the template and the manager.
    /// </remarks>
    private static void WriteExtended(WordprocessingDocument document, WordStores stores, string localName, IReadOnlyCollection<string> namesBefore, string value)
    {
        var part = document.ExtendedFilePropertiesPart ?? document.AddExtendedFilePropertiesPart();
        if (stores.XmlOf(part) is not { } xml)
            return;

        var root = xml.DocumentElement ?? xml.AppendChild(xml.CreateElement(EXTENDED_ROOT, EXTENDED_NAMESPACE))!;
        var elements = root.ChildNodes.OfType<XmlElement>().Where(child => child.NamespaceURI == EXTENDED_NAMESPACE).ToList();
        if (elements.FirstOrDefault(child => child.LocalName == localName) is not { } node)
        {
            node = xml.CreateElement(root.Prefix, localName, EXTENDED_NAMESPACE);
            if (elements.FirstOrDefault(child => !namesBefore.Contains(child.LocalName)) is { } next)
                root.InsertBefore(node, next);
            else
                root.AppendChild(node);
        }

        node.InnerText = value;
        stores.Changed(part);
    }

    private static void WriteCustom(WordprocessingDocument document, string name, string value)
    {
        var part = document.CustomFilePropertiesPart ?? document.AddCustomFilePropertiesPart();
        var properties = part.Properties ??= new OP.Properties();
        var property = properties.Elements<OP.CustomDocumentProperty>().FirstOrDefault(candidate => string.Equals(candidate.Name?.Value, name, StringComparison.OrdinalIgnoreCase));
        if (property is null)
        {
            var nextId = properties.Elements<OP.CustomDocumentProperty>().Select(candidate => candidate.PropertyId?.Value ?? 0).DefaultIfEmpty(FIRST_CUSTOM_ID - 1).Max() + 1;
            property = properties.AppendChild(new OP.CustomDocumentProperty { FormatId = CUSTOM_FORMAT_ID, PropertyId = Math.Max(FIRST_CUSTOM_ID, nextId), Name = name });
        }

        property.RemoveAllChildren();
        property.Append(new VT.VTLPWSTR(value));
    }

    /// <summary>
    /// An element of the core properties.
    /// </summary>
    private sealed record CoreElement(string Namespace, string Prefix, string LocalName);
}