using System.Globalization;
using System.Text;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Reads the field Confirmation of a tool, the sentences which describe a call to the user who confirms it.
/// </summary>
/// <remarks>
/// The field is a text, or a list of texts, each a whole sentence in the language its author chose.
/// A placeholder such as {name} stands for the value of a parameter at the top level of Parameters,
/// and two braces write one brace. A sentence appears only when the model passed every parameter it
/// names, which is why the first sentence names required parameters only: it always appears. The
/// host checks all of this while loading, so that a confirmation never misses what a call sends
/// because of a mistake in its template.<br/><br/>
/// The names become numbers, {0} and so on, because ToolCallSentenceTemplate renders the sentences of
/// the app and of plugins alike: whoever changes what a template there may hold changes this reader too.
/// </remarks>
internal static class ToolPluginConfirmationReader
{
    /// <summary>
    /// Reads the sentences of a tool.
    /// </summary>
    /// <param name="value">The value of the field Confirmation.</param>
    /// <param name="path">Where the field is, for the issues.</param>
    /// <param name="parameters">The parameters of the tool, which the placeholders name.</param>
    /// <param name="areParametersComplete">False when Parameters had issues. A placeholder then names no parameter only because of those, so its sentence gets no issue of its own for it.</param>
    /// <param name="issues">Collects the issues.</param>
    /// <returns>The sentences which could be read.</returns>
    public static IReadOnlyList<ToolPluginConfirmationSentence> Read(LuaValue value, string path, ToolPluginParameterSchema parameters, bool areParametersComplete, ICollection<string> issues)
    {
        var writtenSentences = new List<WrittenSentence>();
        if (ToolPluginLuaValues.TryReadText(value, out var singleSentence))
        {
            if (string.IsNullOrWhiteSpace(singleSentence))
            {
                issues.Add(ToolPluginIssues.MissingConfirmation(path));
                return [];
            }

            writtenSentences.Add(new WrittenSentence(path, singleSentence.Trim()));
        }
        else if (ToolPluginLuaValues.TryReadTable(value, out var table) && ToolPluginLuaValues.TryReadList(table, out var entries) && entries.Count > 0)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                var sentencePath = $"{path}[{index + 1}]";
                if (!ToolPluginLuaValues.TryReadText(entries[index], out var sentence) || string.IsNullOrWhiteSpace(sentence))
                {
                    issues.Add(ToolPluginIssues.InvalidSentence(sentencePath));
                    continue;
                }

                writtenSentences.Add(new WrittenSentence(sentencePath, sentence.Trim()));
            }
        }
        else
        {
            issues.Add(ToolPluginIssues.MissingConfirmation(path));
            return [];
        }

        var sentences = new List<ToolPluginConfirmationSentence>(writtenSentences.Count);
        for (var index = 0; index < writtenSentences.Count; index++)
        {
            var writtenSentence = writtenSentences[index];
            // Counted in code points, as JSON schema counts the length of a text, so an emoji counts once:
            var length = writtenSentence.Text.EnumerateRunes().Count();
            if (length > ToolPluginLimits.MAX_CONFIRMATION_SENTENCE_LENGTH)
                issues.Add(ToolPluginIssues.SentenceTooLong(writtenSentence.Path, length));

            if (TryConvert(writtenSentence, parameters, index is 0, issues, areParametersComplete ? issues : [], out var sentence))
                sentences.Add(sentence);
        }

        return sentences;
    }

    /// <summary>
    /// Reads a sentence again after the prompt injection filter changed it.
    /// </summary>
    /// <remarks>
    /// The filter knows no placeholders, so it may remove one, or a part of it. What is left then
    /// stands for no value anymore and appears as it is written. No value gets lost that way: the
    /// confirmation shows each argument which no sentence names on its own.
    /// </remarks>
    /// <param name="text">The sentence as the filter left it.</param>
    /// <param name="parameters">The parameters of the tool.</param>
    /// <param name="isFirst">Whether this is the first sentence, which always appears.</param>
    /// <returns>The sentence.</returns>
    public static ToolPluginConfirmationSentence ReadFiltered(string text, ToolPluginParameterSchema parameters, bool isFirst)
    {
        if (TryConvert(new WrittenSentence(string.Empty, text), parameters, isFirst, [], [], out var sentence))
            return sentence;

        return new ToolPluginConfirmationSentence(text, text.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal), []);
    }

    /// <summary>
    /// Replaces the names of the placeholders by numbers, as ToolCallSentence expects them.
    /// </summary>
    /// <param name="writtenSentence">The sentence as the plugin wrote it.</param>
    /// <param name="parameters">The parameters of the tool.</param>
    /// <param name="isFirst">Whether this is the first sentence, which always appears.</param>
    /// <param name="issues">Collects the issues.</param>
    /// <param name="placeholderIssues">Collects the issues of placeholders which name no fitting parameter.</param>
    /// <param name="sentence">The sentence with numbered placeholders.</param>
    /// <returns>False when the sentence has an issue.</returns>
    private static bool TryConvert(WrittenSentence writtenSentence, ToolPluginParameterSchema parameters, bool isFirst, ICollection<string> issues, ICollection<string> placeholderIssues, out ToolPluginConfirmationSentence sentence)
    {
        var text = writtenSentence.Text;
        var template = new StringBuilder(text.Length);
        var parameterNames = new List<string>();
        var isValid = true;
        var hasSingleBrace = false;
        for (var position = 0; position < text.Length; position++)
        {
            var character = text[position];
            var next = position + 1 < text.Length ? text[position + 1] : '\0';
            if ((character is '{' && next is '{') || (character is '}' && next is '}'))
            {
                template.Append(character).Append(character);
                position++;
                continue;
            }

            if (character is '{')
            {
                var end = text.IndexOf('}', position + 1);
                var name = end < 0 ? null : text[(position + 1)..end];
                if (name is null || name.Contains('{'))
                {
                    hasSingleBrace = true;
                    continue;
                }

                position = end;
                if (!parameters.PropertyNames.Contains(name, StringComparer.Ordinal))
                {
                    placeholderIssues.Add(ToolPluginIssues.UnknownPlaceholder(writtenSentence.Path, name));
                    isValid = false;
                    continue;
                }

                if (isFirst && !parameters.RequiredNames.Contains(name, StringComparer.Ordinal))
                {
                    placeholderIssues.Add(ToolPluginIssues.OptionalParameterInFirstSentence(writtenSentence.Path, name));
                    isValid = false;
                }

                var number = parameterNames.IndexOf(name);
                if (number < 0)
                {
                    parameterNames.Add(name);
                    number = parameterNames.Count - 1;
                }

                template.Append('{').Append(number.ToString(CultureInfo.InvariantCulture)).Append('}');
                continue;
            }

            if (character is '}')
            {
                hasSingleBrace = true;
                continue;
            }

            template.Append(character);
        }

        if (hasSingleBrace)
        {
            issues.Add(ToolPluginIssues.SingleBrace(writtenSentence.Path));
            isValid = false;
        }

        sentence = new ToolPluginConfirmationSentence(text, template.ToString(), parameterNames);
        return isValid;
    }

    /// <summary>
    /// A sentence as the plugin wrote it.
    /// </summary>
    /// <param name="Path">Where the sentence is, for the issues.</param>
    /// <param name="Text">The sentence.</param>
    private sealed record WrittenSentence(string Path, string Text);
}