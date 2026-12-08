using System.Text;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Finds the fields of a paragraph of a Word document.
/// </summary>
/// <remarks>
/// A field of runs starts with a run holding the beginning of the field, followed by runs with its instruction,
/// one which separates the instruction from the result, the runs of the result, and one which ends the field.
/// Fields may nest, e.g., a property within a condition; only the outer field counts here. A field which does
/// not end in the paragraph it begins in, e.g., a table of contents, is left out, and so are the fields within
/// content controls and text boxes, which belong to those.
/// </remarks>
internal static class WordFields
{
    /// <summary>
    /// Returns the outer fields of a paragraph, in their order: fields of runs and simple fields.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The fields.</returns>
    public static List<WordField> Of(W.Paragraph paragraph)
    {
        var fields = new List<WordField>();
        var open = new Stack<FieldBuilder>();
        foreach (var element in OwnElementsOf(paragraph))
        {
            if (element is W.SimpleField simple)
            {
                if (open.Count is 0)
                    fields.Add(new WordField(paragraph, simple.Instruction?.Value?.Trim() ?? string.Empty, WordOutlineText.Of(simple), null, null, null, simple));

                continue;
            }

            if (element is not W.Run run)
                continue;

            foreach (var child in run.ChildElements)
            {
                switch (child)
                {
                    case W.FieldChar fieldChar when fieldChar.FieldCharType?.Value == W.FieldCharValues.Begin:
                        open.Push(new FieldBuilder(run));
                        break;

                    case W.FieldChar fieldChar when fieldChar.FieldCharType?.Value == W.FieldCharValues.Separate && open.Count > 0:
                        open.Peek().Separate ??= run;
                        break;

                    case W.FieldChar fieldChar when fieldChar.FieldCharType?.Value == W.FieldCharValues.End && open.Count > 0:
                        var field = open.Pop();
                        if (open.Count is 0)
                            fields.Add(new WordField(paragraph, field.Instruction.ToString().Trim(), field.Result.ToString(), field.Begin, field.Separate, run, null));
                        else if (open.Peek().Separate is not null)
                            open.Peek().Result.Append(field.Result);

                        break;

                    case W.FieldCode code when open.Count > 0 && open.Peek().Separate is null:
                        open.Peek().Instruction.Append(code.Text);
                        break;

                    case W.Text text when open.Count > 0 && open.Peek().Separate is not null && !WordOutlineText.IsHidden(run):
                        open.Peek().Result.Append(text.Text);
                        break;
                }
            }
        }

        return fields;
    }

    /// <summary>
    /// Returns the runs and simple fields a paragraph holds itself, in their order, also those within links and
    /// inserted text, but none within content controls, text boxes, deleted text, or the older markup of shapes.
    /// </summary>
    private static IEnumerable<OpenXmlElement> OwnElementsOf(OpenXmlElement element)
    {
        foreach (var child in element.ChildElements)
        {
            switch (child)
            {
                case W.Run or W.SimpleField:
                    yield return child;
                    break;

                case W.SdtRun or W.DeletedRun or W.MoveFromRun or W.TextBoxContent or AlternateContentFallback:
                    break;

                default:
                    foreach (var descendant in OwnElementsOf(child))
                        yield return descendant;

                    break;
            }
        }
    }

    /// <summary>
    /// Collects a field of runs while the runs are read.
    /// </summary>
    private sealed class FieldBuilder(W.Run begin)
    {
        public W.Run Begin { get; } = begin;

        public W.Run? Separate { get; set; }

        public StringBuilder Instruction { get; } = new();

        public StringBuilder Result { get; } = new();
    }
}