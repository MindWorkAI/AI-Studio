namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// How a tool comes to be offered to a model.
/// </summary>
public enum ToolActivation
{
    /// <summary>
    /// Offered when it was selected: by the user, a chat template, a policy, or an assistant.
    /// </summary>
    SELECTION,

    /// <summary>
    /// Offered whenever the chat calls for it, without anybody selecting it.
    /// </summary>
    /// <remarks>
    /// For a tool whose use is already decided somewhere else. Semantic Search is such a tool: the
    /// user picks the data sources of a chat, and a second switch for searching them would only be
    /// a way to contradict the first one. Ask About Attached Image is another one: the user attached
    /// the image. Such a tool never appears in a selection, and it decides on each request whether it
    /// has anything to offer.
    /// </remarks>
    CONTEXT,

    /// <summary>
    /// Offered only by the code which runs the conversation, whenever that code needs it.
    /// </summary>
    /// <remarks>
    /// For a tool which serves the conversation itself instead of the user, such as Search Tools, with
    /// which the model finds its other tools. Nobody selects it, nobody switches it off by its ID, and
    /// no list of tools names it. A selection which names it all the same does not run it: the registry
    /// knows the tool, but leaves offering it to the harness which needs it. The control tools of an agent
    /// are of this kind as well: the registry offers them to a thread whose harness names them, see
    /// IToolHarness.ControlToolIds.
    /// </remarks>
    HARNESS,
}