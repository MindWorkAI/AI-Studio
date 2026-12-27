using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes a field of Word as runs: its beginning, its instruction, its result, and its end.
/// </summary>
internal static class WordComplexField
{
    /// <summary>
    /// Returns the runs of a field, all in one look.
    /// </summary>
    /// <param name="instruction">The instruction, with a space before and after it as Word writes it, e.g., " TOC \o "1-3" ".</param>
    /// <param name="result">What the field shows until Word updates it; null for nothing.</param>
    /// <param name="look">The run properties of every run; null for none.</param>
    /// <returns>The runs, in the order the paragraph takes them.</returns>
    public static List<W.Run> RunsOf(string instruction, string? result, W.RunProperties? look)
    {
        var runs = new List<W.Run>
        {
            RunOf(new W.FieldChar { FieldCharType = W.FieldCharValues.Begin }, look),
            RunOf(new W.FieldCode(instruction) { Space = SpaceProcessingModeValues.Preserve }, look),
            RunOf(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }, look),
        };

        if (result is not null)
            runs.Add(WordSlotText.RunOf(result, look));

        runs.Add(RunOf(new W.FieldChar { FieldCharType = W.FieldCharValues.End }, look));
        return runs;
    }

    private static W.Run RunOf(OpenXmlElement content, W.RunProperties? look)
    {
        var run = new W.Run();
        if (look is not null)
            run.Append(look.CloneNode(true));

        run.Append(content);
        return run;
    }
}