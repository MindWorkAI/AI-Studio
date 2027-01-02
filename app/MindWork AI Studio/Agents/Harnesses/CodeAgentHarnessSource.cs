namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Supplies the agent teams written in C#, as Program.cs registers them.
/// </summary>
/// <remarks>
/// The registry asks this source before every other one, so a team of the app keeps its ID whatever a plugin names its own.
/// </remarks>
public sealed class CodeAgentHarnessSource(IEnumerable<IAgentHarness> harnesses) : IAgentHarnessSource
{
    /// <inheritdoc />
    public string SourceName => "code";

    /// <inheritdoc />
    public IReadOnlyList<IAgentHarness> GetHarnesses() => [..harnesses];
}