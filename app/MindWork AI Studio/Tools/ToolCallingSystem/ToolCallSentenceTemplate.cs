using System.Globalization;
using System.Text;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Puts the values of tool call sentences into their templates, as pieces which keep words and values apart.
/// </summary>
/// <remarks>
/// The confirmation sets every value apart from the words around it, so that a query which the model wrote, with
/// quotation marks and a made-up sentence of its own inside, cannot pass itself off as words of the app. That is
/// why this returns pieces instead of one text, and why it never lets a value go missing: a translation which lost
/// a placeholder still shows the value, at the end of its sentence, since a confirmation must never hide what a
/// call sends. A placeholder without a value, or with a format, stays as it is written.<br/><br/>
/// The sentences of tool plugins reach this as well: ToolPluginConfirmationReader turns their named placeholders
/// into numbered ones. Whoever changes what a template may hold changes that reader too.
/// </remarks>
public static class ToolCallSentenceTemplate
{
    private const string SENTENCE_SEPARATOR = " ";

    private const string ITEM_SEPARATOR = ", ";

    /// <summary>
    /// The pieces of several sentences, read one after another.
    /// </summary>
    /// <param name="sentences">The sentences.</param>
    /// <returns>The pieces, with a space between two sentences.</returns>
    public static IReadOnlyList<ToolCallTextPart> Render(IReadOnlyList<ToolCallSentence> sentences)
    {
        var parts = new List<ToolCallTextPart>();
        foreach (var sentence in sentences)
        {
            if (parts.Count > 0)
                parts.Add(new ToolCallTextPart(SENTENCE_SEPARATOR, false));

            AddSentence(parts, sentence);
        }

        return parts;
    }

    private static void AddSentence(List<ToolCallTextPart> parts, ToolCallSentence sentence)
    {
        var template = sentence.Template;
        var isShown = new bool[sentence.Values.Count];
        var text = new StringBuilder();
        for (var position = 0; position < template.Length; position++)
        {
            var character = template[position];
            var next = position + 1 < template.Length ? template[position + 1] : '\0';
            if ((character is '{' && next is '{') || (character is '}' && next is '}'))
            {
                text.Append(character);
                position++;
                continue;
            }

            if (character is '{' && TryReadPlaceholder(template, position, sentence.Values.Count, out var valueIndex, out var end))
            {
                FlushText(parts, text);
                AddValue(parts, sentence.Values[valueIndex]);
                isShown[valueIndex] = true;
                position = end;
                continue;
            }

            text.Append(character);
        }

        FlushText(parts, text);

        // A translation which lost a placeholder must not hide its value:
        for (var valueIndex = 0; valueIndex < isShown.Length; valueIndex++)
        {
            if (isShown[valueIndex])
                continue;

            parts.Add(new ToolCallTextPart(SENTENCE_SEPARATOR, false));
            AddValue(parts, sentence.Values[valueIndex]);
        }
    }

    /// <summary>
    /// Reads a placeholder such as {0} which names one of the values.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="start">Where the opening brace stands.</param>
    /// <param name="valueCount">How many values the sentence has.</param>
    /// <param name="valueIndex">The value the placeholder names.</param>
    /// <param name="end">Where the closing brace stands.</param>
    /// <returns>True for a placeholder of nothing but digits which names an existing value.</returns>
    private static bool TryReadPlaceholder(string template, int start, int valueCount, out int valueIndex, out int end)
    {
        valueIndex = 0;
        end = template.IndexOf('}', start + 1);
        if (end < 0)
            return false;

        var digits = template.AsSpan(start + 1, end - start - 1);
        if (digits.IsEmpty || digits.ContainsAnyExceptInRange('0', '9'))
            return false;

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out valueIndex) && valueIndex < valueCount;
    }

    private static void FlushText(List<ToolCallTextPart> parts, StringBuilder text)
    {
        if (text.Length is 0)
            return;

        parts.Add(new ToolCallTextPart(text.ToString(), false));
        text.Clear();
    }

    private static void AddValue(List<ToolCallTextPart> parts, ToolCallValue value)
    {
        for (var itemIndex = 0; itemIndex < value.Items.Count; itemIndex++)
        {
            if (itemIndex > 0)
                parts.Add(new ToolCallTextPart(ITEM_SEPARATOR, false));

            parts.Add(new ToolCallTextPart(value.Items[itemIndex], true, value.BreaksAnywhere));
        }
    }
}