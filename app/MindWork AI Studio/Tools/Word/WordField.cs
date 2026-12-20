using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// A field of a Word document within one paragraph: either the runs from its beginning to its end, or a simple field.
/// </summary>
/// <param name="Paragraph">The paragraph which holds the field.</param>
/// <param name="Instruction">The instruction of the field, e.g., <c>DOCPROPERTY Title \* MERGEFORMAT</c>.</param>
/// <param name="Result">The result Word showed when it saved the file.</param>
/// <param name="Begin">The run which begins the field; null for a simple field.</param>
/// <param name="Separate">The run which separates the instruction from the result; null for a simple field, or one without a result.</param>
/// <param name="End">The run which ends the field; null for a simple field.</param>
/// <param name="Simple">The simple field; null for a field of runs.</param>
internal sealed record WordField(W.Paragraph Paragraph, string Instruction, string Result, W.Run? Begin, W.Run? Separate, W.Run? End, W.SimpleField? Simple)
{
    /// <summary>
    /// The data of a form field of the older kind; null for any other field.
    /// </summary>
    public W.FormFieldData? FormData => this.Begin?.GetFirstChild<W.FieldChar>()?.GetFirstChild<W.FormFieldData>();

    /// <summary>
    /// The kind of the field in capitals, e.g., "DOCPROPERTY", or the name of a bookmark for the short form of a reference.
    /// </summary>
    public string Keyword => WordFieldInstruction.TokensOf(this.Instruction) is [var keyword, ..] ? keyword.ToUpperInvariant() : string.Empty;

    /// <summary>
    /// The first argument of the field, e.g., the name of a property or a bookmark, without quotation marks.
    /// </summary>
    public string Argument => WordFieldInstruction.TokensOf(this.Instruction) is [_, var argument, ..] && !argument.StartsWith('\\') ? argument : string.Empty;

    /// <summary>
    /// The picture of a date or time, e.g., <c>dd.MM.yyyy</c>, from the switch <c>\@</c>; empty when the field states none.
    /// </summary>
    public string DatePicture => WordFieldInstruction.SwitchOf(this.Instruction, "\\@");
}