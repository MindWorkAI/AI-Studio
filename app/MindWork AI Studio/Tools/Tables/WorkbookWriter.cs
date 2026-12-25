using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AIStudio.Tools.Tables;

/// <summary>
/// Writes a table into a new Excel file with a single sheet.
/// </summary>
/// <remarks>
/// The parts of the file are written one after the other straight into the ZIP archive, and the cells of a row are
/// forgotten once they stand there. The Open XML SDK would create such a file in the update mode of ZipArchive, which
/// keeps every part in memory until the end.<br/><br/>
///
/// The texts stand in their cells rather than in a list of their own, which Excel does itself once it saves the file.
/// Such a cell is a text whatever it says, so nothing in the table ever computes: there is no formula in this class.
/// </remarks>
internal static partial class WorkbookWriter
{
    private const string MAIN_NAMESPACE = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RELATIONSHIPS_NAMESPACE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PACKAGE_RELATIONSHIPS_NAMESPACE = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string CONTENT_TYPES_NAMESPACE = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string CORE_PROPERTIES_NAMESPACE = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string CORE_PROPERTIES_RELATIONSHIP = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string DUBLIN_CORE_NAMESPACE = "http://purl.org/dc/elements/1.1/";
    private const string DUBLIN_CORE_TERMS_NAMESPACE = "http://purl.org/dc/terms/";
    private const string SCHEMA_INSTANCE_NAMESPACE = "http://www.w3.org/2001/XMLSchema-instance";

    private const string RELATIONSHIPS_CONTENT_TYPE = "application/vnd.openxmlformats-package.relationships+xml";
    private const string CORE_PROPERTIES_CONTENT_TYPE = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string WORKBOOK_CONTENT_TYPE = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string SHEET_CONTENT_TYPE = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";
    private const string STYLES_CONTENT_TYPE = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string WORKBOOK_PATH = "xl/workbook.xml";
    private const string SHEET_PATH = "xl/worksheets/sheet1.xml";
    private const string STYLES_PATH = "xl/styles.xml";
    private const string CORE_PROPERTIES_PATH = "docProps/core.xml";
    private const string SHEET_RELATIONSHIP_ID = "rId1";

    // The styles of the cells, in the order in which WriteStyles lists them. The first one is that of a cell without any:
    // LibreOffice takes nothing from it, so every cell names another one.
    private const string PLAIN_STYLE = "1";
    private const string HEADER_STYLE = "2";
    private const string WRAPPED_STYLE = "3";
    private const string DATE_STYLE = "4";

    /// <summary>
    /// The number format which Excel shows as the short date of the language of the user.
    /// </summary>
    private const string DATE_NUMBER_FORMAT = "14";

    /// <summary>
    /// How wide a column is at least, in characters. A date fits in every language.
    /// </summary>
    private const int MIN_COLUMN_WIDTH = 11;

    /// <summary>
    /// How wide a column is at most, in characters. A longer text continues in the next line of its cell.
    /// </summary>
    private const int MAX_COLUMN_WIDTH = 60;

    /// <summary>
    /// What a column has left and right of its text, in characters.
    /// </summary>
    private const int COLUMN_PADDING = 2;

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="stream">Where it goes.</param>
    /// <param name="table">The table, which has to fit into an Excel file, see WorkbookCells.</param>
    /// <param name="sheetName">The name of the sheet, see WorkbookSheetName.</param>
    /// <param name="description">What the properties of the file say about it; empty for nothing.</param>
    /// <param name="createdUtc">When the file was created.</param>
    /// <param name="token">The cancellation token.</param>
    public static void Write(Stream stream, TableData table, string sheetName, string description, DateTime createdUtc, CancellationToken token)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        WritePart(archive, "[Content_Types].xml", WriteContentTypes);
        WritePart(archive, "_rels/.rels", WritePackageRelationships);
        WritePart(archive, CORE_PROPERTIES_PATH, writer => WriteCoreProperties(writer, description, createdUtc));
        WritePart(archive, WORKBOOK_PATH, writer => WriteWorkbook(writer, sheetName));
        WritePart(archive, "xl/_rels/workbook.xml.rels", WriteWorkbookRelationships);
        WritePart(archive, STYLES_PATH, WriteStyles);
        WritePart(archive, SHEET_PATH, writer => WriteSheet(writer, table, token));
    }

    private static void WritePart(ZipArchive archive, string path, Action<XmlWriter> write)
    {
        using var stream = archive.CreateEntry(path, CompressionLevel.Optimal).Open();

        // The line breaks of the cells have to stay as they are:
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }

    private static void WriteContentTypes(XmlWriter writer)
    {
        writer.WriteStartElement("Types", CONTENT_TYPES_NAMESPACE);
        writer.WriteStartElement("Default", CONTENT_TYPES_NAMESPACE);
        writer.WriteAttributeString("Extension", "rels");
        writer.WriteAttributeString("ContentType", RELATIONSHIPS_CONTENT_TYPE);
        writer.WriteEndElement();
        WriteContentType(writer, CORE_PROPERTIES_PATH, CORE_PROPERTIES_CONTENT_TYPE);
        WriteContentType(writer, WORKBOOK_PATH, WORKBOOK_CONTENT_TYPE);
        WriteContentType(writer, STYLES_PATH, STYLES_CONTENT_TYPE);
        WriteContentType(writer, SHEET_PATH, SHEET_CONTENT_TYPE);
        writer.WriteEndElement();
    }

    private static void WriteContentType(XmlWriter writer, string path, string contentType)
    {
        writer.WriteStartElement("Override", CONTENT_TYPES_NAMESPACE);
        writer.WriteAttributeString("PartName", $"/{path}");
        writer.WriteAttributeString("ContentType", contentType);
        writer.WriteEndElement();
    }

    private static void WritePackageRelationships(XmlWriter writer)
    {
        writer.WriteStartElement("Relationships", PACKAGE_RELATIONSHIPS_NAMESPACE);
        WriteRelationship(writer, "rId1", $"{RELATIONSHIPS_NAMESPACE}/officeDocument", WORKBOOK_PATH);
        WriteRelationship(writer, "rId2", CORE_PROPERTIES_RELATIONSHIP, CORE_PROPERTIES_PATH);
        writer.WriteEndElement();
    }

    private static void WriteWorkbookRelationships(XmlWriter writer)
    {
        writer.WriteStartElement("Relationships", PACKAGE_RELATIONSHIPS_NAMESPACE);
        WriteRelationship(writer, SHEET_RELATIONSHIP_ID, $"{RELATIONSHIPS_NAMESPACE}/worksheet", $"/{SHEET_PATH}");
        WriteRelationship(writer, "rId2", $"{RELATIONSHIPS_NAMESPACE}/styles", $"/{STYLES_PATH}");
        writer.WriteEndElement();
    }

    private static void WriteRelationship(XmlWriter writer, string id, string type, string target)
    {
        writer.WriteStartElement("Relationship", PACKAGE_RELATIONSHIPS_NAMESPACE);
        writer.WriteAttributeString("Id", id);
        writer.WriteAttributeString("Type", type);
        writer.WriteAttributeString("Target", target);
        writer.WriteEndElement();
    }

    private static void WriteCoreProperties(XmlWriter writer, string description, DateTime createdUtc)
    {
        writer.WriteStartElement("cp", "coreProperties", CORE_PROPERTIES_NAMESPACE);
        writer.WriteAttributeString("xmlns", "dcterms", null, DUBLIN_CORE_TERMS_NAMESPACE);
        if (description.Length > 0)
            writer.WriteElementString("dc", "description", DUBLIN_CORE_NAMESPACE, description);

        WriteTime(writer, "created", createdUtc);
        WriteTime(writer, "modified", createdUtc);
        writer.WriteEndElement();
    }

    private static void WriteTime(XmlWriter writer, string name, DateTime timeUtc)
    {
        writer.WriteStartElement("dcterms", name, DUBLIN_CORE_TERMS_NAMESPACE);
        writer.WriteAttributeString("xsi", "type", SCHEMA_INSTANCE_NAMESPACE, "dcterms:W3CDTF");
        writer.WriteString(timeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    private static void WriteWorkbook(XmlWriter writer, string sheetName)
    {
        writer.WriteStartElement("workbook", MAIN_NAMESPACE);
        writer.WriteStartElement("sheets", MAIN_NAMESPACE);
        writer.WriteStartElement("sheet", MAIN_NAMESPACE);
        writer.WriteAttributeString("name", sheetName);
        writer.WriteAttributeString("sheetId", "1");
        writer.WriteAttributeString("r", "id", RELATIONSHIPS_NAMESPACE, SHEET_RELATIONSHIP_ID);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteStyles(XmlWriter writer)
    {
        writer.WriteStartElement("styleSheet", MAIN_NAMESPACE);
        writer.WriteRaw($"""
            <fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="5"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="top"/></xf><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf><xf numFmtId="{DATE_NUMBER_FORMAT}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment vertical="top"/></xf></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            """);
        writer.WriteEndElement();
    }

    private static void WriteSheet(XmlWriter writer, TableData table, CancellationToken token)
    {
        var columnNames = Enumerable.Range(0, table.Columns.Count).Select(ColumnNameOf).ToArray();
        writer.WriteStartElement("worksheet", MAIN_NAMESPACE);
        writer.WriteStartElement("dimension", MAIN_NAMESPACE);
        writer.WriteAttributeString("ref", $"A1:{columnNames[^1]}{table.Rows.Count + 1}");
        writer.WriteEndElement();
        WriteView(writer);
        WriteColumns(writer, table);

        writer.WriteStartElement("sheetData", MAIN_NAMESPACE);
        WriteRow(writer, 1, columnNames, index => WriteText(writer, $"{columnNames[index]}1", table.Columns[index].Name, HEADER_STYLE));
        for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            token.ThrowIfCancellationRequested();
            var row = table.Rows[rowIndex];
            var rowNumber = rowIndex + 2;
            WriteRow(writer, rowNumber, columnNames, index => WriteCell(writer, $"{columnNames[index]}{rowNumber}", table.Columns[index].Type, row[index]));
        }

        writer.WriteEndElement();
        WriteIgnoredErrors(writer, table, columnNames);
        writer.WriteEndElement();
    }

    /// <summary>
    /// Keeps the header in sight while the user scrolls.
    /// </summary>
    private static void WriteView(XmlWriter writer)
    {
        writer.WriteStartElement("sheetViews", MAIN_NAMESPACE);
        writer.WriteStartElement("sheetView", MAIN_NAMESPACE);
        writer.WriteAttributeString("tabSelected", "1");
        writer.WriteAttributeString("workbookViewId", "0");
        writer.WriteStartElement("pane", MAIN_NAMESPACE);
        writer.WriteAttributeString("ySplit", "1");
        writer.WriteAttributeString("topLeftCell", "A2");
        writer.WriteAttributeString("activePane", "bottomLeft");
        writer.WriteAttributeString("state", "frozen");
        writer.WriteEndElement();
        writer.WriteStartElement("selection", MAIN_NAMESPACE);
        writer.WriteAttributeString("pane", "bottomLeft");
        writer.WriteAttributeString("activeCell", "A2");
        writer.WriteAttributeString("sqref", "A2");
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteColumns(XmlWriter writer, TableData table)
    {
        writer.WriteStartElement("cols", MAIN_NAMESPACE);
        for (var index = 0; index < table.Columns.Count; index++)
        {
            var columnIndex = index;
            var width = table.Rows.Select(row => WidthOf(row[columnIndex])).Append(WidthOf(table.Columns[index].Name)).Max();
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            writer.WriteStartElement("col", MAIN_NAMESPACE);
            writer.WriteAttributeString("min", number);
            writer.WriteAttributeString("max", number);
            writer.WriteAttributeString("width", (Math.Clamp(width, MIN_COLUMN_WIDTH, MAX_COLUMN_WIDTH) + COLUMN_PADDING).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("customWidth", "1");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteRow(XmlWriter writer, int rowNumber, string[] columnNames, Action<int> writeCell)
    {
        writer.WriteStartElement("row", MAIN_NAMESPACE);
        writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
        for (var index = 0; index < columnNames.Length; index++)
            writeCell(index);

        writer.WriteEndElement();
    }

    private static void WriteCell(XmlWriter writer, string reference, TableColumnType type, string cell)
    {
        switch (type)
        {
            case TableColumnType.NUMBER:
                WriteValue(writer, reference, cell, PLAIN_STYLE);
                break;

            case TableColumnType.DATE:
                WriteValue(writer, reference, cell.Length == 0 ? cell : WorkbookCells.DayNumberOf(cell).ToString(CultureInfo.InvariantCulture), DATE_STYLE);
                break;

            case TableColumnType.BOOLEAN:
                WriteValue(writer, reference, cell.Length == 0 ? cell : cell is TableCells.TRUE_TEXT ? "1" : "0", PLAIN_STYLE, cellType: "b");
                break;

            default:
                WriteText(writer, reference, cell, cell.Contains('\n') || cell.Contains('\r') || WidthOf(cell) > MAX_COLUMN_WIDTH ? WRAPPED_STYLE : PLAIN_STYLE);
                break;
        }
    }

    private static void WriteValue(XmlWriter writer, string reference, string value, string style, string? cellType = null)
    {
        if (value.Length == 0)
            return;

        WriteCellStart(writer, reference, style, cellType);
        writer.WriteElementString("v", MAIN_NAMESPACE, value);
        writer.WriteEndElement();
    }

    private static void WriteText(XmlWriter writer, string reference, string text, string style)
    {
        if (text.Length == 0)
            return;

        WriteCellStart(writer, reference, style, "inlineStr");
        writer.WriteStartElement("is", MAIN_NAMESPACE);
        writer.WriteStartElement("t", MAIN_NAMESPACE);
        writer.WriteAttributeString("xml", "space", null, "preserve");

        // A line break within a cell is a single LF, and _x000A_ stands for a character, unless its first one is escaped:
        writer.WriteString(EscapeSequence().Replace(text.Replace("\r\n", "\n").Replace('\r', '\n'), "_x005F_"));
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteCellStart(XmlWriter writer, string reference, string style, string? cellType)
    {
        writer.WriteStartElement("c", MAIN_NAMESPACE);
        writer.WriteAttributeString("r", reference);
        writer.WriteAttributeString("s", style);
        if (cellType is not null)
            writer.WriteAttributeString("t", cellType);
    }

    /// <summary>
    /// Keeps Excel from marking an ID such as 007 as a mistake, because it is a number stored as a text.
    /// </summary>
    private static void WriteIgnoredErrors(XmlWriter writer, TableData table, string[] columnNames)
    {
        var textColumns = columnNames.Where((_, index) => table.Columns[index].Type is TableColumnType.TEXT).ToList();
        if (textColumns.Count == 0 || table.Rows.Count == 0)
            return;

        writer.WriteStartElement("ignoredErrors", MAIN_NAMESPACE);
        writer.WriteStartElement("ignoredError", MAIN_NAMESPACE);
        writer.WriteAttributeString("sqref", string.Join(' ', textColumns.Select(name => $"{name}2:{name}{table.Rows.Count + 1}")));
        writer.WriteAttributeString("numberStoredAsText", "1");
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    /// <summary>
    /// The name of a column, e.g., A, Z, or AA.
    /// </summary>
    /// <param name="index">The index of the column, counted from 0.</param>
    internal static string ColumnNameOf(int index)
    {
        const int LETTERS = 26;
        var name = string.Empty;
        for (var rest = index + 1; rest > 0; rest = (rest - 1) / LETTERS)
            name = (char)('A' + (rest - 1) % LETTERS) + name;

        return name;
    }

    /// <summary>
    /// How wide the longest line of a text is, in characters.
    /// </summary>
    private static int WidthOf(string text)
    {
        var longest = 0;
        var width = 0;
        foreach (var character in text)
        {
            width = character is '\n' or '\r' ? 0 : width + (IsWide(character) ? 2 : 1);
            longest = Math.Max(longest, width);
        }

        return longest;
    }

    /// <summary>
    /// Whether a character takes about twice the width of a Latin one, such as those of Chinese, Japanese, and Korean.
    /// </summary>
    private static bool IsWide(char character) => character is >= '\u1100' and <= '\u115F' or >= '\u2E80' and <= '\uA4CF' or >= '\uAC00' and <= '\uD7A3' or >= '\uF900' and <= '\uFAFF' or >= '\uFE30' and <= '\uFE6F' or >= '\uFF00' and <= '\uFF60';

    [GeneratedRegex("_(?=x[0-9A-Fa-f]{4}_)")]
    private static partial Regex EscapeSequence();
}