using System.Text;
using System.Xml;

using DocumentFormat.OpenXml.Packaging;

using AP = DocumentFormat.OpenXml.ExtendedProperties;
using OP = DocumentFormat.OpenXml.CustomProperties;
using VT = DocumentFormat.OpenXml.VariantTypes;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the properties of a Word document, which DOCPROPERTY fields show: the built-in ones of the core and
/// extended properties, and custom ones.
/// </summary>
/// <remarks>
/// A DOCPROPERTY field of a property which the document lacks shows an error once Word updates it, so a property
/// which is neither built in nor present becomes a custom property.
/// </remarks>
internal static class WordDocumentProperties
{
    private const string CORE_NAMESPACE = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string DUBLIN_CORE_NAMESPACE = "http://purl.org/dc/elements/1.1/";
    private const string CORE_ROOT = "coreProperties";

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
    /// <param name="name">The name of the property, as DOCPROPERTY fields name it, e.g., "Title" or a custom name.</param>
    /// <param name="value">The value.</param>
    public static void Write(WordprocessingDocument document, string name, string value)
    {
        if (CORE.TryGetValue(name, out var element))
        {
            WriteCore(document, element, value);
            return;
        }

        if (string.Equals(name, "Company", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "Manager", StringComparison.OrdinalIgnoreCase))
        {
            var extended = document.ExtendedFilePropertiesPart ?? document.AddExtendedFilePropertiesPart();
            var properties = extended.Properties ??= new AP.Properties();
            if (string.Equals(name, "Company", StringComparison.OrdinalIgnoreCase))
                properties.Company = new AP.Company(value);
            else
                properties.Manager = new AP.Manager(value);

            return;
        }

        WriteCustom(document, name, value);
    }

    private static void WriteCore(WordprocessingDocument document, CoreElement element, string value)
    {
        var part = document.CoreFilePropertiesPart ?? document.AddCoreFilePropertiesPart();
        var xml = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
        using (var stream = part.GetStream(FileMode.OpenOrCreate, FileAccess.Read))
        {
            if (stream.Length > 0)
            {
                using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                xml.Load(reader);
            }
        }

        var root = xml.DocumentElement ?? xml.AppendChild(xml.CreateElement("cp", CORE_ROOT, CORE_NAMESPACE))!;
        var node = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(child => child.LocalName == element.LocalName && child.NamespaceURI == element.Namespace)
                   ?? (XmlElement)root.AppendChild(xml.CreateElement(element.Prefix, element.LocalName, element.Namespace))!;

        node.InnerText = value;
        using var output = part.GetStream(FileMode.Create, FileAccess.Write);
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
        xml.Save(writer);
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