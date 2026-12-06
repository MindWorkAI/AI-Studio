namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What a story of the window "Another reality" of the BeyondFacts Lab is: a scene the AI made up, or the summary of a
/// text which the lab found on the web and checked.
/// </summary>
/// <remarks>
/// The names are stored, so they never change. The lab settles the kind when it tells the story, see
/// BflStoryVerification, and never changes it later.
/// </remarks>
public enum BflStoryKind
{
    /// <summary>
    /// A fictional scene, which the AI wrote; it shows a possible perspective and is no report about real people.
    /// </summary>
    FICTIONAL_SCENE,

    /// <summary>
    /// The summary of a text which the web search found and the lab read, with its author, its work, and its address.
    /// </summary>
    LITERATURE,
}