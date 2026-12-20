using AIStudio.Tools.Word;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Reads how the lists of a written document look.
/// </summary>
internal static class TestWordLists
{
    /// <summary>
    /// A list three levels deep, whose last item holds a further paragraph.
    /// </summary>
    public const string NESTED_LIST = "- One\n  - Two\n    - Three\n\n      More of three";

    /// <summary>
    /// Returns where the text of a paragraph starts: as its own indentation states it, or else as the level of its
    /// numbering does, which Word lets win over the indentation of the style.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="numbering">The numbering of the document.</param>
    /// <returns>The indentation from the left margin, in twentieths of a point; null when neither states it.</returns>
    public static int? TextStartOf(W.Paragraph paragraph, W.Numbering numbering)
    {
        var properties = paragraph.ParagraphProperties;
        if (properties?.Indentation is { } indentation)
            return WordNumbers.Read(indentation.Left?.Value);

        if (properties?.NumberingProperties is not { NumberingId.Val.Value: var instanceId } numberingProperties)
            return null;

        var level = numberingProperties.NumberingLevelReference?.Val?.Value ?? 0;
        var definitionId = numbering.Elements<W.NumberingInstance>().Single(instance => instance.NumberID?.Value == instanceId).AbstractNumId!.Val!.Value;
        return WordNumbers.Read(numbering.Elements<W.AbstractNum>()
            .Single(definition => definition.AbstractNumberId?.Value == definitionId)
            .Elements<W.Level>()
            .Single(candidate => candidate.LevelIndex?.Value == level)
            .PreviousParagraphProperties?.Indentation?.Left?.Value);
    }

    /// <summary>
    /// Returns where the text of each paragraph of a list three levels deep, see NESTED_LIST, starts when no level
    /// moves in further than the given limit.
    /// </summary>
    /// <param name="limit">How far a list may move in at most, in twentieths of a point.</param>
    /// <returns>The indentations of the three items and of the further paragraph of the last one.</returns>
    public static int?[] TextStartsOfNestedList(int limit) => [
        Math.Min(WordNumbering.IndentationOf(0), limit),
        Math.Min(WordNumbering.IndentationOf(1), limit),
        Math.Min(WordNumbering.IndentationOf(2), limit),
        Math.Min(WordNumbering.IndentationOf(2), limit),
    ];
}