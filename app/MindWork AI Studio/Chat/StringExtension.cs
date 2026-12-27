using AIStudio.Chat.Charts;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Chat;

public static class StringExtensions
{
    /// <param name="text">The text.</param>
    extension(string text)
    {
        /// <summary>
        /// The text without the thinking which a model may open its answer with, cf. InlineThinking.
        /// </summary>
        /// <returns>The very same text when it holds no such thinking, nothing while the thinking is still open, and otherwise the answer behind it.</returns>
        public string RemoveThinkTags()
        {
            if (InlineThinking.FindAnswer(text) is not { } answer)
                return string.Empty;

            var (offset, length) = answer.GetOffsetAndLength(text.Length);
            return length == text.Length ? text : text.Substring(offset, length);
        }

        /// <summary>
        /// Whether the text holds anything to read besides the thinking which a model may open its answer with.
        /// </summary>
        /// <remarks>
        /// Tells what RemoveThinkTags would leave without copying it: the chat asks with every chunk of an answer,
        /// and a model which thinks out loud writes long texts.
        /// </remarks>
        public bool HasTextBeyondThinkTags => InlineThinking.FindAnswer(text) is { } answer && !text.AsSpan()[answer].IsWhiteSpace();

        /// <summary>
        /// The text of an answer as the user reads it: without the thinking which a model may open it
        /// with, and without any note of AI Studio which the model wrote into it itself.
        /// </summary>
        /// <remarks>
        /// AI Studio puts its note in front of the earlier answers in the request only, see
        /// ToolCallHistoryNote. A model which sees it there may imitate it and start its new answer with
        /// one. Such a note is no part of the answer, and it is no truth either: it names tool calls
        /// which may never have happened. A note which is still open while the answer streams is
        /// removed up to the end of the text.
        /// </remarks>
        /// <returns>The text without both, or the very same instance when it holds neither.</returns>
        public string RemoveTextNotMeantForUser() => ToolCallHistoryNote.RemoveNotesWrittenByModel(text.RemoveThinkTags());

        /// <summary>
        /// The text of an answer as it leaves the chat, e.g., through the clipboard, into a document, or to the model
        /// with the next message: as the user reads it, and without the anchors of its charts.
        /// </summary>
        /// <remarks>
        /// Only the chat knows the anchors, see ChatChartMarkdown. A document would show them as text, and a model
        /// which reads them may write one itself. The title and the table of each chart stay.<br/><br/>
        /// Never write the result back into the answer: the chat would no longer find its charts.
        /// </remarks>
        /// <returns>The text without all of these, or the very same instance when it holds none.</returns>
        public string RemoveTextNotMeantOutsideTheChat() => ChatChartMarkdown.WithoutAnchors(text.RemoveTextNotMeantForUser());

        /// <summary>
        /// Shortens a text to the given number of characters, and marks the cut with three dots.
        /// </summary>
        /// <remarks>
        /// Never cuts between the two halves of a surrogate pair, which no JSON writer takes.<br/><br/>
        /// Takes and returns a string rather than a span on purpose: most texts are short enough, and
        /// those come back as the very same instance. Only a text which is cut costs one new string.
        /// </remarks>
        /// <param name="maxCharacters">How many characters of the text to keep at most, the dots not counted.</param>
        /// <returns>The text as it was when it is short enough, otherwise its beginning followed by three dots.</returns>
        public string Shorten(int maxCharacters)
        {
            if (text.Length <= maxCharacters)
                return text;

            var end = char.IsHighSurrogate(text[maxCharacters - 1]) ? maxCharacters - 1 : maxCharacters;
            return string.Concat(text.AsSpan(0, end).TrimEnd(), "...");
        }
    }
}