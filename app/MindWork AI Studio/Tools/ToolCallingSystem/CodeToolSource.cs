namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Supplies the tools and collections written in C#, as Program.cs registers them.
/// </summary>
/// <remarks>
/// For a tool implemented in the app itself, the definition and the implementation are one
/// object: the implementation states what it is. That removes the string key that used to join a
/// definition file to its class, and with it the failure where a typo in that key made the tool
/// disappear with nothing but a warning in the log.<br/><br/>
/// The registry asks this source before every other one, so the tools of the app win every
/// conflict, e.g., over a function name a plugin chose as well.
/// </remarks>
public sealed class CodeToolSource(IEnumerable<IToolImplementation> implementations, IEnumerable<IToolCollection> collections) : IToolSource
{
    /// <inheritdoc />
    public string SourceName => "code";

    /// <inheritdoc />
    public ToolSourceContribution GetContribution()
    {
        var implementationList = implementations.ToList();
        return new(implementationList, implementationList.Select(implementation => implementation.GetDefinition()).ToList(), collections.ToList());
    }
}