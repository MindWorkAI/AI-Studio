namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Supplies tools to the registry: their implementations, their definitions, and the collections they form.
/// </summary>
/// <remarks>
/// Where a tool comes from and what a tool is are two different questions. AI Studio's own tools
/// are written in C#, plugin authors will describe theirs in Lua, and the assistants are to be
/// offered as tools as well — each arrives differently, yet the registry validates and serves
/// them all the same way.<br/><br/>
/// A source is asked whenever the registry is built, see ToolRegistry.Rebuild, and has to answer
/// with what it knows at that moment. What it answers must not change until it is asked again:
/// the registry keeps the answer, and a source whose tools changed, e.g., because a plugin was
/// loaded, needs the registry rebuilt. What a tool offers in a single request may still differ
/// from its definition: the tool tailors its function to the request then, see
/// IToolImplementation.ResolveFunctionAsync.
/// </remarks>
public interface IToolSource
{
    /// <summary>
    /// A name for this source, used in log messages about the tools it supplied.
    /// </summary>
    public string SourceName { get; }

    /// <summary>
    /// The tools and collections this source knows right now.
    /// </summary>
    /// <remarks>
    /// May contain tools and collections the registry then rejects. Validating them is the
    /// registry's job, so that every source is held to the same rules — including the ones written
    /// by plugin authors, whose tools AI Studio does not control.
    /// </remarks>
    public ToolSourceContribution GetContribution();
}