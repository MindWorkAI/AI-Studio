namespace AIStudio.Tools.Word;

/// <summary>
/// A block which goes into a place of a Word template: a block of the content, or one which the AI task wrote anew so
/// that it fits the template, see WordFillPlan.Rewritten.
/// </summary>
/// <param name="Index">The index of the block among the blocks of the content, or among those written anew, starting with 0.</param>
/// <param name="IsRewritten">Whether the AI task wrote the block anew.</param>
public readonly record struct WordBlockReference(int Index, bool IsRewritten)
{
    /// <summary>
    /// Refers to a block of the content.
    /// </summary>
    /// <param name="index">The index of the block among the blocks of the content, starting with 0.</param>
    public static WordBlockReference OfContent(int index) => new(index, false);

    /// <summary>
    /// Refers to a block which the AI task wrote anew.
    /// </summary>
    /// <param name="index">The index of the block in WordFillPlan.Rewritten, starting with 0.</param>
    public static WordBlockReference OfRewritten(int index) => new(index, true);
}