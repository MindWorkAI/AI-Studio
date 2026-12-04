using System.Text;
using System.Xml;

using DocumentFormat.OpenXml.Packaging;

namespace AIStudio.Tools.Word;

/// <summary>
/// The XML parts of a Word document which a fill writes values into: the core and extended document properties,
/// which DOCPROPERTY fields show, and every store which content controls are bound to.
/// </summary>
/// <remarks>
/// A fill reads each part once, on first use, and every value which goes into it changes that same copy. At the end,
/// Save writes each changed part once. Two values in one part, e.g., the title and the subject of the core
/// properties, would otherwise each write a copy of their own, and the later one would bring back the sample of the
/// earlier one.
/// </remarks>
internal sealed class WordStores
{
    private readonly Dictionary<OpenXmlPart, XmlDocument?> parts = [];
    private readonly HashSet<OpenXmlPart> changed = [];

    /// <summary>
    /// Returns the XML of a part, read on first use.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The XML, which is empty for an empty part; null when the part holds no XML.</returns>
    public XmlDocument? XmlOf(OpenXmlPart part)
    {
        if (this.parts.TryGetValue(part, out var known))
            return known;

        var xml = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
        try
        {
            using var stream = part.GetStream(FileMode.OpenOrCreate, FileAccess.Read);
            if (stream.Length > 0)
            {
                using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                xml.Load(reader);
            }
        }
        catch (XmlException)
        {
            // A part which holds no XML takes no value:
            this.parts[part] = null;
            return null;
        }

        this.parts[part] = xml;
        return xml;
    }

    /// <summary>
    /// Notes that the XML of a part changed, so that Save writes it.
    /// </summary>
    /// <param name="part">The part, whose XML came from XmlOf.</param>
    public void Changed(OpenXmlPart part) => this.changed.Add(part);

    /// <summary>
    /// Writes every changed part, once.
    /// </summary>
    public void Save()
    {
        foreach (var part in this.changed)
        {
            if (this.parts.GetValueOrDefault(part) is not { } xml)
                continue;

            using var stream = part.GetStream(FileMode.Create, FileAccess.Write);
            using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
            xml.Save(writer);
        }

        this.changed.Clear();
    }
}