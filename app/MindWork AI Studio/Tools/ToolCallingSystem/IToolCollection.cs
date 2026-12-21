namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A tool collection written in C#: what it is, and how the app presents it.
/// </summary>
/// <remarks>
/// Like a tool written in C#, a collection states its own definition, so no string key has to join
/// a definition to its texts. Whether a collection exists right now is not its own question: it
/// exists as long as one of its tools does, see IToolImplementation.IsAvailable.
/// </remarks>
public interface IToolCollection
{
    public ToolCollectionDefinition GetDefinition();

    public string Icon { get; }

    public string GetDisplayName();

    public string GetDescription();

    /// <summary>
    /// Two or three requests which show in a chat what the tools of this collection can do together.
    /// </summary>
    /// <remarks>
    /// In place of the requests of its tools, which the chat never asks, see IToolImplementation.GetTryRequests.
    /// </remarks>
    public IReadOnlyList<string> GetTryRequests() => [];

    /// <summary>
    /// Whether each source of the content of this collection sets the provider confidence it needs, as each mailbox does.
    /// </summary>
    /// <remarks>
    /// The collection answers for all of its tools; what its tools say about it counts no more, as with the name.
    /// </remarks>
    /// <returns>The name and an explanation for the tool settings, or null when the minimum of the collection is all there is.</returns>
    public PerSourceConfidence? GetPerSourceConfidence() => null;
}