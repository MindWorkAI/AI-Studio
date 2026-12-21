namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What the window "Another reality" of the BeyondFacts Lab does right now, see BflStoryTeller.
/// </summary>
public enum BflStoryActivity
{
    /// <summary>
    /// The lab suggests a perspective; nothing goes to the web.
    /// </summary>
    SUGGESTING_PERSPECTIVE,

    /// <summary>
    /// The lab searches the web for a published text from the perspective.
    /// </summary>
    SEARCHING_LITERATURE,

    /// <summary>
    /// The lab writes a fictional scene from the perspective; nothing goes to the web.
    /// </summary>
    WRITING_SCENE
}