using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Tells the user why a stored result cannot be used.
/// </summary>
public static class CalculationResultIssueExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CalculationResultIssueExtensions).Namespace, nameof(CalculationResultIssueExtensions));

    /// <param name="issue">Why the result cannot be used.</param>
    extension(CalculationResultIssue issue)
    {
        /// <summary>
        /// The issue as a sentence for the user.
        /// </summary>
        public string Message => issue switch
        {
            CalculationResultIssue.MISSING => TB("The file of this result no longer exists."),
            CalculationResultIssue.FROM_NEWER_VERSION => TB("This result comes from a newer version of AI Studio, which this version cannot read."),
            _ => TB("The file of this result cannot be read. It may be damaged."),
        };
    }
}