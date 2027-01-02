namespace AIStudio.Agents.Sessions;

public static class AgentMaterialKindExtensions
{
    /// <param name="kind">The kind.</param>
    extension(AgentMaterialKind kind)
    {
        /// <summary>
        /// The name of the kind in the result of a tool, for the models.
        /// </summary>
        public string ResultName => kind switch
        {
            AgentMaterialKind.REPORT => "report",
            AgentMaterialKind.NOTE => "note",
            AgentMaterialKind.FINAL => "final",

            _ => "tool_result",
        };
    }
}