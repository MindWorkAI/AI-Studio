namespace AIStudio.Models;

/// <summary>
/// How a model gets a further tool in the middle of an answer.
/// </summary>
/// <remarks>
/// A question only some models ask, and only in the API of their own vendor. A new entry in the list of tools is all
/// that most models need. The newer models of Anthropic and OpenAI, however, check what they thought in the earlier
/// rounds of an answer against the tools which stood in the request back then: Claude refuses the request once the
/// list changed, and GPT forgets its thoughts without a word. Both offer another way instead, a different one each.
///
/// Every other adapter writes a further tool into the list, whatever the rules say about the model. A gateway which
/// sells these models under the chat completion API takes none of the other ways.
/// </remarks>
public enum ToolLoading
{
    /// <summary>
    /// No rule says anything about it, so a further tool goes to the end of the list.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// A further tool goes to the end of the list.
    /// </summary>
    TOOL_LIST,

    /// <summary>
    /// The list holds every tool from the start and never changes. The model does not see a tool marked as deferred
    /// before the result of a tool refers to it.
    /// </summary>
    DEFERRED_TOOLS,

    /// <summary>
    /// The list never changes. A further tool arrives with an item of the conversation, which keeps its place there.
    /// </summary>
    INPUT_ITEM,
}