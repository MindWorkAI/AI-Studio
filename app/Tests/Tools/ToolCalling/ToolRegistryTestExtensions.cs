using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Shortens what most tests of the tool registry ask for.
/// </summary>
internal static class ToolRegistryTestExtensions
{
    /// <param name="registry">The registry to ask.</param>
    extension(ToolRegistry registry)
    {
        /// <summary>
        /// The tools the model may call in a request, whether it gets them right away or has to load them first.
        /// </summary>
        /// <param name="context">The request being prepared.</param>
        /// <param name="selectedToolIds">The tools or collections selected for the request.</param>
        /// <param name="mayRunTools">Whether the request may run tools at all.</param>
        public async Task<IReadOnlyList<RunnableTool>> GetRunnableToolsAsync(ToolResolutionContext context, IEnumerable<string> selectedToolIds, bool mayRunTools) => (await registry.GetOfferAsync(context, selectedToolIds, mayRunTools)).Tools;
    }
}