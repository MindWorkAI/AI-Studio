namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// What a test template of forms holds besides its subject line, its sample chapter, and its two sections.
/// </summary>
/// <param name="LegacyFormFields">Whether the template holds form fields of the older kind: a date with a help text, a length
/// limit, and a format, a check box, a list, and a field which shows the current date.</param>
/// <param name="FramedFields">Whether two frames hold values at fixed positions on the first page: one with a form field
/// above a line of text, and one of two form fields, whose frame comes from its style.</param>
/// <param name="HeaderLabels">Whether text boxes in the header of the first page label the frames: one right above the
/// first frame, and one of two lines left of the second frame, line by line.</param>
/// <param name="Bookmarks">Whether bookmarks mark places: around a name, at an empty place, around two paragraphs, and
/// one which Word keeps for itself.</param>
/// <param name="PropertyFields">Whether fields show document properties, one of them twice, and a date, and whether
/// the header of the following pages repeats the bookmarked name with a reference and with the short form of one.</param>
/// <param name="PropertiesTable">Whether a table of labels and values holds an empty value and a sample one.</param>
/// <param name="ContentControls">Whether content controls take values: text which shows its placeholder, a date, a list,
/// a check box, two controls bound to the title of the document, a group around a control, and a picture.</param>
/// <param name="TextBox">Whether a text box on the first page holds a sample number, with a copy in the older markup of shapes.</param>
/// <param name="HiddenText">Whether the subject line and a label in the header hide an instruction from the reader.</param>
/// <param name="NoteColumns">Whether the last section runs in two columns of different widths, the second one after a column
/// break, and text boxes in the header of the following pages label both columns.</param>
/// <param name="RowsTable">Whether a table without borders holds the sample entries of the last section instead of
/// paragraphs: two rows of an entry with a note beside it, of a fixed height, and a row which hints at further ones, with
/// text boxes in the header of the following pages above its columns. With NoteColumns, the table is wider than the
/// first column of its section.</param>
/// <param name="RowsTableHeader">Whether that table starts with a row which names its columns and which Word repeats on every page.</param>
/// <param name="RowsTableSum">Whether that table ends with a row with a sum below the samples, which stays in every document.</param>
/// <param name="FieldLabelRow">Whether the header of the following pages holds further labels besides those of the columns,
/// as headers of minutes do: a line of small labels, several above the first column and one above the second, which ends
/// nearer to the text than the labels of the columns, and a lone label below them above the second column.</param>
/// <param name="Placeholders">Whether the template is prepared with placeholders of AI Studio: values within sentences,
/// one of them split into three runs by the marks of the spell checker; a list; the table of contents and the content
/// alone in their paragraphs; a name the catalog does not know; one within a link; a table of the last section whose row
/// repeats for each agenda item, between a row which names its columns and a row which stays; and the number of the
/// minutes and the date in the header of the following pages, the date in a text box there.</param>
/// <param name="ReportPages">Whether the template holds the pages a report keeps besides its chapters: a page kept free
/// after the first one, of empty paragraphs whose last one breaks the page, a table of contents in a content control
/// before the sample chapter, and at the end a list of figures and an index, each a field whose result Word generates.</param>
/// <param name="EdgeBookmarks">Whether bookmarks around paragraphs only touch a paragraph at their edges: one ends at the
/// start of the closing of a letter, as Word writes it, one starts behind a label, and one starts within a text.</param>
internal sealed record TestWordFormTemplateOptions(bool LegacyFormFields = false, bool FramedFields = false, bool HeaderLabels = false, bool Bookmarks = false, bool PropertyFields = false, bool PropertiesTable = false, bool ContentControls = false, bool TextBox = false, bool HiddenText = false, bool NoteColumns = false, bool RowsTable = false, bool RowsTableHeader = false, bool RowsTableSum = false, bool FieldLabelRow = false, bool Placeholders = false, bool ReportPages = false, bool EdgeBookmarks = false)
{
    /// <summary>
    /// A template which holds everything at once, but sample entries as paragraphs rather than in a table.
    /// </summary>
    public static readonly TestWordFormTemplateOptions ALL = new(true, true, true, true, true, true, true, true, true, true);
}