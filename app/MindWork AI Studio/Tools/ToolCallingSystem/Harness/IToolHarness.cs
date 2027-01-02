namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Whoever drives a conversation which nobody leads by hand, such as the run of an agent, and decides itself what its model may call.
/// </summary>
/// <remarks>
/// A chat has none: there, the selection of the user counts alone. Set for a thread in ChatThread.RuntimeToolHarness,
/// which is also where a control tool finds whom it serves. See "Control Tools" in documentation/Tools.md.
/// </remarks>
public interface IToolHarness
{
    /// <summary>
    /// The tools with which the model steers the work itself, such as handing in a plan or a report, in the order the model gets them.
    /// </summary>
    /// <remarks>
    /// Each of them has the activation HARNESS, see ToolActivation; the registry leaves any other out. They come before
    /// every other tool, and the model always knows them from the start, since it could not even end its work without them.
    /// </remarks>
    public IReadOnlyList<string> ControlToolIds { get; }

    /// <summary>
    /// The other tools the model may get, by their own IDs.
    /// </summary>
    /// <remarks>
    /// Never the ID of a collection: a selection always names a whole one, and this set picks the tools out of it. It
    /// limits every tool, one which offers itself from the context of the chat included. It selects none, though: a tool
    /// which waits for its selection also has to be among the selected tools of the thread.
    /// </remarks>
    public IReadOnlySet<string> AllowedToolIds { get; }
}