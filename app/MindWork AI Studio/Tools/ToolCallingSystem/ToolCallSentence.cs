namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// One sentence of a tool call description, such as "The AI wants to search the web for '{0}'."
/// </summary>
/// <remarks>
/// The template is a whole translated sentence, and only data takes the place of its placeholders: a query, an
/// address, a number, a name, or a date. A translated part of a sentence never goes into another sentence, since
/// German, for one, needs another case for it depending on the words around it. A sentence never addresses the
/// reader either, so it reads right in both forms of address; the confirmation adds the question itself.<br/><br/>
/// The placeholders are written as for string.Format, without a format: {0}, {1}, and so on, in the order of the
/// values. ToolCallSentenceTemplate puts the values in.
/// </remarks>
/// <param name="Template">The translated sentence, with a placeholder for each value.</param>
/// <param name="Values">The values, in the order of their placeholders.</param>
public sealed record ToolCallSentence(string Template, IReadOnlyList<ToolCallValue> Values)
{
    /// <summary>
    /// A sentence without any value.
    /// </summary>
    /// <param name="template">The translated sentence.</param>
    public ToolCallSentence(string template) : this(template, [])
    {
    }
}