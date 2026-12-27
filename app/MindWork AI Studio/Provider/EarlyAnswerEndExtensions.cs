using AIStudio.Tools.PluginSystem;

namespace AIStudio.Provider;

/// <summary>
/// Tells the user why an answer ended early.
/// </summary>
public static class EarlyAnswerEndExtensions
{
    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(EarlyAnswerEndExtensions).Namespace, nameof(EarlyAnswerEndExtensions));

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(EarlyAnswerEndExtensions).Namespace, nameof(EarlyAnswerEndExtensions));

    extension(EarlyAnswerEnd earlyEnd)
    {
        /// <summary>
        /// Says why the answer ended, what the user can do about it, and that tools did not run, when some did not.
        /// </summary>
        /// <param name="hasText">Whether anything of the answer is left to read.</param>
        /// <returns>The localized sentences, without the explanation of the provider, see EarlyAnswerEnd.Explanation.</returns>
        public string ToUserMessage(bool hasText)
        {
            var message = earlyEnd.Reason switch
            {
                EarlyAnswerEndReason.OUTPUT_LIMIT when hasText => TA("This answer is incomplete, because it reached the maximum length of an answer. Ask the AI to continue, or ask for less at once. If this happens again, start a new conversation."),
                EarlyAnswerEndReason.OUTPUT_LIMIT => TA("The AI reached the maximum length of an answer before it wrote anything, for example, because it was thinking for a long time. Ask for less at once, or choose another model."),

                EarlyAnswerEndReason.CONTEXT_WINDOW when hasText => TA("This answer is incomplete, because the conversation fills the context window of the model. Start a new conversation, or choose a model which reads more at once."),
                EarlyAnswerEndReason.CONTEXT_WINDOW => TA("The AI could not answer, because the conversation fills the context window of the model. Start a new conversation, or choose a model which reads more at once."),

                EarlyAnswerEndReason.REFUSAL => TA("The AI declined to answer. Rephrase your request, or choose another model. As long as the request stays in the conversation, the same model will probably decline again."),
                EarlyAnswerEndReason.CONTENT_FILTER => TA("The content filter of the provider stopped this answer. Rephrase your request, or choose another model."),

                _ => TA("The provider ended this answer early, so it may be incomplete. Send your request again, or choose another model."),
            };

            return earlyEnd.LeftOutToolCalls ? $"{message} {TB("AI Studio did not run the tools which the AI requested last.")}" : message;
        }
    }

    extension(EarlyAnswerEndReason reason)
    {
        /// <summary>
        /// Says why an answer is no result, for a place which needs the whole answer and shows no conversation, such as
        /// the row of a file in a batch run.
        /// </summary>
        /// <remarks>
        /// One sentence without any advice: what the user can do depends on the place.
        /// </remarks>
        public string ResultFailure => reason switch
        {
            EarlyAnswerEndReason.OUTPUT_LIMIT => TB("The answer reached its maximum length before it was complete."),
            EarlyAnswerEndReason.CONTEXT_WINDOW => TB("The context window of the model was full before the answer was complete."),
            EarlyAnswerEndReason.REFUSAL => TB("The AI declined to answer."),
            EarlyAnswerEndReason.CONTENT_FILTER => TB("The content filter of the provider stopped the answer."),

            _ => TB("The provider ended the answer before it was complete."),
        };
    }
}