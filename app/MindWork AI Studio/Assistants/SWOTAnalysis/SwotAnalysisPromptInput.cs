namespace AIStudio.Assistants.SWOTAnalysis;

internal static class SwotAnalysisPromptInput
{
    public static string BuildSections(
        string analysisSubject,
        string analysisGoal,
        string analysisFocus,
        SwotContextualKnowledge contextualKnowledge,
        string sharedResearch = "") =>
        $"""
         <analysis-subject>
         {analysisSubject}
         </analysis-subject>

         <analysis-goal>
         {analysisGoal}
         </analysis-goal>

         <analysis-focus>
         {FocusOrDefault(analysisFocus)}
         </analysis-focus>

         <contextual-knowledge>
         {contextualKnowledge.Describe()}
         </contextual-knowledge>
         {SharedResearchSection(sharedResearch)}
         """;

    /// <summary>
    /// What the model which describes an image of the contextual knowledge is asked about it.
    /// </summary>
    /// <remarks>
    /// The subject of the analysis stays out: it may be a whole report, and that model would read all of it once per image.
    /// </remarks>
    public static string BuildImageQuestion(string analysisGoal, string analysisFocus) =>
        $"""
         The image belongs to the material for a SWOT analysis, which looks for strengths, weaknesses, opportunities, and
         threats. What does the image contribute to it? Give every fact, figure, and statement in the image which matters
         for the analysis, with its exact values and wording. Somebody else writes the analysis itself.

         # What the analysis is for
         {analysisGoal}

         # What the analysis focuses on
         {FocusOrDefault(analysisFocus)}
         """;

    /// <summary>
    /// The analysis focus, or what stands in for a focus nobody gave.
    /// </summary>
    public static string FocusOrDefault(string analysisFocus) => string.IsNullOrWhiteSpace(analysisFocus)
        ? "No additional analysis focus was provided."
        : analysisFocus;

    /// <summary>
    /// The shared-research section, which follows the other sections; empty without research.
    /// </summary>
    public static string SharedResearchSection(string sharedResearch) => string.IsNullOrWhiteSpace(sharedResearch)
        ? string.Empty
        : $"""

           <shared-research>
           {sharedResearch.Trim()}
           </shared-research>
           """;
}