using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.DocumentSegments;

public static class SegmentRunOutcomeExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SegmentRunOutcomeExtensions).Namespace, nameof(SegmentRunOutcomeExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(SegmentRunOutcomeExtensions).Namespace, nameof(SegmentRunOutcomeExtensions));

    extension(SegmentRunOutcome outcome)
    {
        /// <summary>
        /// Tells the user why there is no new document to save; empty when there is one.
        /// </summary>
        public string NoNewDocumentReason => outcome switch
        {
            SegmentRunOutcome.NOTHING_CHANGED => TB("The AI model left the text of the document as it is, so there is no new document to save."),
            SegmentRunOutcome.NO_USABLE_ANSWER => TA("The AI model gave no usable answer for any section of the document, so there is no new document to save. Please try again, or choose another model."),
            SegmentRunOutcome.ONLY_SUSPICIOUS_CONTENT => TB("This document cannot be processed because of possible prompt injections: No text was left once AI Studio had removed them. So there is no new document to save."),

            _ => string.Empty,
        };
    }
}