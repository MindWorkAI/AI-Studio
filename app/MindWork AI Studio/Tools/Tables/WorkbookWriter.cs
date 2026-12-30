using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Tables;

/// <summary>
/// Writes tables into a new Excel file, each onto a sheet of its own, and the input values their formulas use onto another one.
/// </summary>
/// <remarks>
/// The parts of the file are written one after the other straight into the ZIP archive, and the cells of a row are
/// forgotten once they stand there, see ITableRows. The Open XML SDK would create such a file in the update mode of ZipArchive, which
/// keeps every part in memory until the end.<br/><br/>
///
/// The texts stand in their cells rather than in a list of their own, which Excel does itself once it saves the file.
/// Such a cell is a text whatever it says, so nothing computes but the formulas which the runtime checked, see
/// ComputedTable.<br/><br/>
///
/// Every formula stands there together with its result, which a program that does not compute shows and reads. Excel
/// computes all of them once more when it opens the file, so should a result ever differ, the user sees that of Excel.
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
    private const string STYLES_PATH = "xl/styles.xml";
    private const string CORE_PROPERTIES_PATH = "docProps/core.xml";

    // The styles of the cells, in the order in which WriteStyles lists them. The first one is that of a cell without any:
    // LibreOffice takes nothing from it, so every cell names another one. Behind them come those of the number formats.
    private const string PLAIN_STYLE = "1";
    private const string HEADER_STYLE = "2";
    private const string WRAPPED_STYLE = "3";
    private const string DATE_STYLE = "4";

    /// <summary>
    /// The number format which Excel shows as the short date of the language of the user.
    /// </summary>
    private const string DATE_NUMBER_FORMAT = "14";

    /// <summary>
    /// How many styles there are in front of those of the number formats.
    /// </summary>
    private const int FIXED_STYLE_COUNT = 5;

    /// <summary>
    /// The first ID which a file may give a number format of its own. The ones below are those which Excel brings along.
    /// </summary>
    private const int FIRST_NUMBER_FORMAT_ID = 164;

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
    /// The room which a number with a format has left to grow, in characters: three digits and the separator before them.
    /// </summary>
    /// <remarks>
    /// Once the user changes an input value, the results may get longer, and a spreadsheet shows ##### in place of a number
    /// which does not fit. One without a format loses decimals instead.
    /// </remarks>
    private const int NUMBER_RESERVE = 4;

    /// <summary>
    /// How many ranges of cells an entry names at most which keeps Excel from marking mistakes. A file may hold any number of
    /// such entries, but the programs which read it limit how much a single one may say.
    /// </summary>
    private const int MAX_RANGES_WITH_IGNORED_ERRORS = 1_000;

    /// <summary>
    /// Writes a file with a table, and with a second sheet for its input values when it has some.
    /// </summary>
    /// <param name="stream">Where it goes.</param>
    /// <param name="computed">The table, which has to fit into an Excel file, see WorkbookCells.</param>
    /// <param name="sheetName">The name of the sheet, see WorkbookSheetName.</param>
    /// <param name="description">What the properties of the file say about it; empty for nothing.</param>
    /// <param name="createdUtc">When the file was created.</param>
    /// <param name="token">The cancellation token.</param>
    public static void Write(Stream stream, ComputedTable computed, string sheetName, string description, DateTime createdUtc, CancellationToken token)
    {
        var sheets = new List<WorkbookSheet> { new(sheetName, computed) };
        if (computed.Table.Inputs.Count > 0)
        {
            var texts = WorkbookInputSheet.NextTo(sheetName);
            sheets.Add(new(texts.Name, new WorkbookInputRows(texts, computed)));
        }

        Write(stream, sheets, computed, description, createdUtc, token);
    }

    /// <summary>
    /// Writes a file with tables which hold no formulas.
    /// </summary>
    /// <param name="stream">Where it goes.</param>
    /// <param name="sheets">The sheets, at least one, each with a name of its own. All of them have to fit into an Excel file, see WorkbookCells.</param>
    /// <param name="description">What the properties of the file say about it; empty for nothing.</param>
    /// <param name="createdUtc">When the file was created.</param>
    /// <param name="token">The cancellation token.</param>
    public static void Write(Stream stream, IReadOnlyList<WorkbookSheet> sheets, string description, DateTime createdUtc, CancellationToken token) => Write(stream, sheets, computed: null, description, createdUtc, token);

    private static void Write(Stream stream, IReadOnlyList<WorkbookSheet> sheets, ComputedTable? computed, string description, DateTime createdUtc, CancellationToken token)
    {
        var formatsOfColumns = sheets.SelectMany(sheet => sheet.Rows.Columns).Select(column => column.Format);
        var formatsOfInputs = (computed?.Table.Inputs ?? []).Select(input => input.Format);
        List<TableNumberFormat> formats = [..formatsOfColumns.Concat(formatsOfInputs).OfType<TableNumberFormat>().Distinct()];
        var stylesOfFormats = formats.Index().ToDictionary(format => format.Item, format => (FIXED_STYLE_COUNT + format.Index).ToString(CultureInfo.InvariantCulture));

        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        WritePart(archive, "[Content_Types].xml", writer => WriteContentTypes(writer, sheets.Count));
        WritePart(archive, "_rels/.rels", WritePackageRelationships);
        WritePart(archive, CORE_PROPERTIES_PATH, writer => WriteCoreProperties(writer, description, createdUtc));
        WritePart(archive, WORKBOOK_PATH, writer => WriteWorkbook(writer, sheets, computed));
        WritePart(archive, "xl/_rels/workbook.xml.rels", writer => WriteWorkbookRelationships(writer, sheets.Count));
        WritePart(archive, STYLES_PATH, writer => WriteStyles(writer, formats));
        for (var index = 0; index < sheets.Count; index++)
        {
            var sheetIndex = index;
            WritePart(archive, SheetPathOf(sheetIndex), writer => WriteSheet(writer, sheets[sheetIndex], isOpen: sheetIndex == 0, stylesOfFormats, token));
        }
    }

    private static string SheetPathOf(int index) => $"xl/worksheets/sheet{index + 1}.xml";

    /// <summary>
    /// The ID under which the workbook refers to a sheet. The one behind those of all sheets is that of the styles.
    /// </summary>
    private static string RelationshipIdOf(int index) => $"rId{index + 1}";

    private static void WritePart(ZipArchive archive, string path, Action<XmlWriter> write)
    {
        using var stream = archive.CreateEntry(path, CompressionLevel.Optimal).Open();

        // The line breaks of the cells have to stay as they are:
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.None });
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }

    private static void WriteContentTypes(XmlWriter writer, int sheetCount)
    {
        writer.WriteStartElement("Types", CONTENT_TYPES_NAMESPACE);
        writer.WriteStartElement("Default", CONTENT_TYPES_NAMESPACE);
        writer.WriteAttributeString("Extension", "rels");
        writer.WriteAttributeString("ContentType", RELATIONSHIPS_CONTENT_TYPE);
        writer.WriteEndElement();
        WriteContentType(writer, CORE_PROPERTIES_PATH, CORE_PROPERTIES_CONTENT_TYPE);
        WriteContentType(writer, WORKBOOK_PATH, WORKBOOK_CONTENT_TYPE);
        WriteContentType(writer, STYLES_PATH, STYLES_CONTENT_TYPE);
        for (var index = 0; index < sheetCount; index++)
            WriteContentType(writer, SheetPathOf(index), SHEET_CONTENT_TYPE);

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

    private static void WriteWorkbookRelationships(XmlWriter writer, int sheetCount)
    {
        writer.WriteStartElement("Relationships", PACKAGE_RELATIONSHIPS_NAMESPACE);
        for (var index = 0; index < sheetCount; index++)
            WriteRelationship(writer, RelationshipIdOf(index), $"{RELATIONSHIPS_NAMESPACE}/worksheet", $"/{SheetPathOf(index)}");

        WriteRelationship(writer, RelationshipIdOf(sheetCount), $"{RELATIONSHIPS_NAMESPACE}/styles", $"/{STYLES_PATH}");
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

    private static void WriteWorkbook(XmlWriter writer, IReadOnlyList<WorkbookSheet> sheets, ComputedTable? computed)
    {
        writer.WriteStartElement("workbook", MAIN_NAMESPACE);
        writer.WriteStartElement("sheets", MAIN_NAMESPACE);
        for (var index = 0; index < sheets.Count; index++)
        {
            writer.WriteStartElement("sheet", MAIN_NAMESPACE);
            writer.WriteAttributeString("name", sheets[index].Name);
            writer.WriteAttributeString("sheetId", (index + 1).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("r", "id", RELATIONSHIPS_NAMESPACE, RelationshipIdOf(index));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        if (computed?.InputNames is { Count: > 0 } inputNames)
            WriteInputNames(writer, sheets[^1].Name, inputNames);

        if (computed?.Results.Any() is true)
        {
            writer.WriteStartElement("calcPr", MAIN_NAMESPACE);
            writer.WriteAttributeString("fullCalcOnLoad", "1");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    /// <summary>
    /// Gives the cells of the input values the names by which the formulas use them.
    /// </summary>
    private static void WriteInputNames(XmlWriter writer, string sheetName, IReadOnlyList<string> inputNames)
    {
        var quotedSheetName = $"'{sheetName.Replace("'", "''")}'";
        writer.WriteStartElement("definedNames", MAIN_NAMESPACE);
        for (var index = 0; index < inputNames.Count; index++)
        {
            writer.WriteStartElement("definedName", MAIN_NAMESPACE);
            writer.WriteAttributeString("name", inputNames[index]);
            writer.WriteString($"{quotedSheetName}!$B${index + 2}");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteStyles(XmlWriter writer, List<TableNumberFormat> formats)
    {
        writer.WriteStartElement("styleSheet", MAIN_NAMESPACE);
        if (formats.Count > 0)
            WriteNumberFormats(writer, formats);

        var stylesOfFormats = string.Concat(formats.Select((_, index) => $"""<xf numFmtId="{FIRST_NUMBER_FORMAT_ID + index}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment vertical="top"/></xf>"""));
        writer.WriteRaw($"""
            <fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="{FIXED_STYLE_COUNT + formats.Count}"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="top"/></xf><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="top" wrapText="1"/></xf><xf numFmtId="{DATE_NUMBER_FORMAT}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment vertical="top"/></xf>{stylesOfFormats}</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            """);
        writer.WriteEndElement();
    }

    private static void WriteNumberFormats(XmlWriter writer, List<TableNumberFormat> formats)
    {
        writer.WriteStartElement("numFmts", MAIN_NAMESPACE);
        writer.WriteAttributeString("count", formats.Count.ToString(CultureInfo.InvariantCulture));
        for (var index = 0; index < formats.Count; index++)
        {
            writer.WriteStartElement("numFmt", MAIN_NAMESPACE);
            writer.WriteAttributeString("numFmtId", (FIRST_NUMBER_FORMAT_ID + index).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("formatCode", formats[index].Code);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteSheet(XmlWriter writer, WorkbookSheet sheet, bool isOpen, Dictionary<TableNumberFormat, string> stylesOfFormats, CancellationToken token)
    {
        var columns = sheet.Rows.Columns;
        var columnNames = Enumerable.Range(0, columns.Count).Select(WorkbookCells.ColumnNameOf).ToArray();
        writer.WriteStartElement("worksheet", MAIN_NAMESPACE);
        writer.WriteStartElement("dimension", MAIN_NAMESPACE);
        writer.WriteAttributeString("ref", $"A1:{columnNames[^1]}{sheet.Rows.RowCount + 1}");
        writer.WriteEndElement();
        WriteView(writer, isOpen);
        WriteColumns(writer, sheet, token);

        writer.WriteStartElement("sheetData", MAIN_NAMESPACE);
        WriteRow(writer, 1, columnNames, index => WriteText(writer, $"{columnNames[index]}1", columns[index].Name, HEADER_STYLE));
        var rowNumber = 1;
        foreach (var cells in sheet.Rows.ReadRows(token))
        {
            rowNumber++;
            var cellRow = rowNumber;
            WriteRow(writer, cellRow, columnNames, index => WriteCell(writer, $"{columnNames[index]}{cellRow}", cells[index], stylesOfFormats));
        }

        writer.WriteEndElement();
        WriteIgnoredErrors(writer, sheet.Rows, columnNames);
        writer.WriteEndElement();
    }

    /// <summary>
    /// Keeps the header in sight while the user scrolls.
    /// </summary>
    private static void WriteView(XmlWriter writer, bool isOpen)
    {
        writer.WriteStartElement("sheetViews", MAIN_NAMESPACE);
        writer.WriteStartElement("sheetView", MAIN_NAMESPACE);
        if (isOpen)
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

    private static void WriteColumns(XmlWriter writer, WorkbookSheet sheet, CancellationToken token)
    {
        var widths = sheet.Rows.Columns.Select(column => WidthOf(column.Name)).ToArray();
        foreach (var cells in sheet.Rows.ReadRows(token).Take(sheet.MeasuredRowCount))
        {
            for (var index = 0; index < widths.Length; index++)
                widths[index] = Math.Max(widths[index], WidthOf(cells[index]));
        }

        writer.WriteStartElement("cols", MAIN_NAMESPACE);
        for (var index = 0; index < widths.Length; index++)
        {
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            writer.WriteStartElement("col", MAIN_NAMESPACE);
            writer.WriteAttributeString("min", number);
            writer.WriteAttributeString("max", number);
            writer.WriteAttributeString("width", (Math.Clamp(widths[index], MIN_COLUMN_WIDTH, MAX_COLUMN_WIDTH) + COLUMN_PADDING).ToString(CultureInfo.InvariantCulture));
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

    private static void WriteCell(XmlWriter writer, string reference, TableCell tableCell, Dictionary<TableNumberFormat, string> stylesOfFormats)
    {
        var styleOfNumber = tableCell.Format is { } format ? stylesOfFormats[format] : PLAIN_STYLE;
        if (tableCell.Formula is { } formula)
        {
            WriteFormula(writer, reference, tableCell.Type is TableColumnType.DATE ? DATE_STYLE : styleOfNumber, formula);
            return;
        }

        var cell = tableCell.Text;
        switch (tableCell.Type)
        {
            case TableColumnType.NUMBER:
                WriteValue(writer, reference, cell, styleOfNumber);
                break;

            case TableColumnType.DATE:
                WriteValue(writer, reference, cell.Length == 0 ? cell : WorkbookCells.DayNumberOf(cell).ToString(CultureInfo.InvariantCulture), DATE_STYLE);
                break;

            case TableColumnType.BOOLEAN:
                WriteValue(writer, reference, cell.Length == 0 ? cell : cell is TableCells.TRUE_TEXT ? "1" : "0", PLAIN_STYLE, cellType: "b");
                break;

            default:
                WriteText(writer, reference, cell, StyleOfText(cell));
                break;
        }
    }

    private static string StyleOfText(string text) => text.Contains('\n') || text.Contains('\r') || WidthOf(text) > MAX_COLUMN_WIDTH ? WRAPPED_STYLE : PLAIN_STYLE;

    /// <summary>
    /// Writes a formula and its result, with all the digits of a number.
    /// </summary>
    private static void WriteFormula(XmlWriter writer, string reference, string styleOfNumber, FormulaResult formula)
    {
        string value;
        switch (formula.Value)
        {
            case { Number: { } number }:
                value = WorkbookCells.ExactTextOf(number);
                WriteCellStart(writer, reference, styleOfNumber, cellType: null);
                break;

            case { Boolean: { } boolean }:
                value = boolean ? "1" : "0";
                WriteCellStart(writer, reference, PLAIN_STYLE, "b");
                break;

            case { Text: { } text }:
                value = EscapeText(text);
                WriteCellStart(writer, reference, StyleOfText(text), "str");
                break;

            default:
                throw new InvalidOperationException($"The formula in the cell {reference} has no result.");
        }

        writer.WriteElementString("f", MAIN_NAMESPACE, formula.Formula);
        writer.WriteElementString("v", MAIN_NAMESPACE, value);
        writer.WriteEndElement();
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
        writer.WriteString(EscapeText(text));
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    /// <summary>
    /// Writes a text the way Excel reads it: _x000A_ stands for a character, unless its first one is escaped.
    /// </summary>
    private static string EscapeText(string text) => EscapeSequence().Replace(TableCells.WithLineBreaksOfSpreadsheets(text), "_x005F_");

    private static void WriteCellStart(XmlWriter writer, string reference, string style, string? cellType)
    {
        writer.WriteStartElement("c", MAIN_NAMESPACE);
        writer.WriteAttributeString("r", reference);
        writer.WriteAttributeString("s", style);
        if (cellType is not null)
            writer.WriteAttributeString("t", cellType);
    }

    /// <summary>
    /// Keeps Excel from marking an ID such as 007 as a mistake, because it is a number stored as a text. The same holds for
    /// the name of a column, such as a year.
    /// </summary>
    private static void WriteIgnoredErrors(XmlWriter writer, ITableRows rows, string[] columnNames)
    {
        List<string> ranges = [];
        if (rows.Columns.Any(column => double.TryParse(column.Name, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            ranges.Add($"A1:{columnNames[^1]}1");

        if (rows.RowCount > 0)
            ranges.AddRange(columnNames.Where((_, index) => rows.Columns[index].Type is TableColumnType.TEXT).Select(name => $"{name}2:{name}{rows.RowCount + 1}"));

        if (ranges.Count == 0)
            return;

        writer.WriteStartElement("ignoredErrors", MAIN_NAMESPACE);
        foreach (var rangesOfEntry in ranges.Chunk(MAX_RANGES_WITH_IGNORED_ERRORS))
        {
            writer.WriteStartElement("ignoredError", MAIN_NAMESPACE);
            writer.WriteAttributeString("sqref", string.Join(' ', rangesOfEntry));
            writer.WriteAttributeString("numberStoredAsText", "1");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    /// <summary>
    /// How wide a cell is, in characters.
    /// </summary>
    /// <remarks>
    /// A number with a format is as wide as the format makes it. Of the other results of formulas, only a text counts: Excel
    /// shows at most 11 characters of a number, however many digits it has, and those fit in every column.
    /// </remarks>
    private static int WidthOf(TableCell cell) => cell switch
    {
        { Type: TableColumnType.NUMBER, Format: { } format, Text.Length: > 0 } => WidthOf(format.Show(double.Parse(cell.Text, NumberStyles.Float, CultureInfo.InvariantCulture))) + NUMBER_RESERVE,
        { Formula: null } or { Type: TableColumnType.TEXT } => WidthOf(cell.Text),
        _ => 0,
    };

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