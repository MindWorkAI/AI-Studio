using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Where the reader of the outline of a Word template is while it walks the document.
/// </summary>
/// <param name="Part">The URI of the part, e.g., of the main document or of a header.</param>
/// <param name="Location">Where this is, as a model reads it, e.g., "body, first page".</param>
/// <param name="Surface">The pages this shows on: <see cref="WordTemplateOutlineReader.FIRST_PAGE"/>, or the part of a header or footer, or the later pages of the body.</param>
/// <param name="Area">The page and the text area of the section which shows this.</param>
/// <param name="IsBody">Whether this is the body of the document.</param>
/// <param name="Block">The index of the block of the body which holds this; null outside the body.</param>
/// <param name="TextBox">Where the text box which holds this lies; null outside a text box, or when its position is not known.</param>
/// <param name="IsInTextBox">Whether this lies in a text box.</param>
/// <param name="IsInTable">Whether this lies in a table.</param>
/// <param name="IsBeforeFirstHeading">Whether this lies before the first heading of the body, or the body has no heading.</param>
/// <param name="TableRow">The number of the row, starting with 1, of the table of the block whose rows may repeat, see RowTable, also for what lies in a table within that row; null anywhere else.</param>
/// <param name="IsInNote">Whether this lies in a footnote or an endnote.</param>
/// <param name="IsInRowControl">Whether this lies in a row of a table within a content control, e.g., one of Word's repeating sections.</param>
/// <param name="IsInInnerTable">Whether this lies in a table within another table.</param>
/// <param name="RowTable">The table of the block of the body whose rows may repeat for the entries of a collection, see <see cref="WordTemplateOutlineReader.RowTableOf"/>; null outside the body, or when the block holds no such table.</param>
internal readonly record struct WordOutlineContext(string Part, string Location, string Surface, WordTextArea Area, bool IsBody, int? Block, WordPageBox? TextBox, bool IsInTextBox, bool IsInTable, bool IsBeforeFirstHeading, int? TableRow = null, bool IsInNote = false, bool IsInRowControl = false, bool IsInInnerTable = false, W.Table? RowTable = null);