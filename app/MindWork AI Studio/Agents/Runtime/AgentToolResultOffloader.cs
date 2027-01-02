using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Agents.Runtime;

/// <summary>
/// Turns the large tool results of a run into materials of its session, so that they do not fill the context window of the model.
/// </summary>
/// <remarks>
/// The run needs the tool read_material, since the model reads only the beginning of such a result.
/// </remarks>
/// <param name="store">The store of the materials.</param>
/// <param name="session">The session of the run.</param>
/// <param name="thread">The thread of the run.</param>
/// <param name="runId">The number of the run.</param>
/// <param name="stepId">The number of the step of the plan the run works on, or null.</param>
public sealed class AgentToolResultOffloader(AgentMaterialStore store, AgentSession session, ChatThread thread, int runId, int? stepId) : IToolResultOffloader
{
    /// <summary>
    /// How many characters a result has at least to become a material.
    /// </summary>
    public const int MINIMUM_CHARACTERS = 20_000;

    /// <summary>
    /// How many characters of the beginning stay in the context of the model.
    /// </summary>
    public const int SHOWN_CHARACTERS = 4_000;

    /// <summary>
    /// How many characters of the beginning tell the other runs what the material is about.
    /// </summary>
    private const int SUMMARY_CHARACTERS = 300;

    /// <inheritdoc />
    public async Task<OffloadedToolResult?> OffloadAsync(OffloadableToolResult result, CancellationToken token)
    {
        // A page of a material would otherwise become a material itself, and nobody would ever read it. The same holds for
        // the beginnings of the reports of a delegation, which are materials already:
        if (result.ToolId is ToolSelectionRules.READ_MATERIAL_TOOL_ID or ToolSelectionRules.DELEGATE_TASKS_TOOL_ID || result.Content.Length < MINIMUM_CHARACTERS)
            return null;

        //
        // The thread takes over what the result demands only after this. And what the thread demands already counts for the
        // result as well: the model may have asked the tool about something internal, and the result repeats it.
        //
        var material = await store.AddAsync(session, new(AgentMaterialKind.TOOL_RESULT, $"Result of {result.ToolId}", result.Content, thread.CaptureRestrictions().StricterOf(result.Restrictions))
        {
            Summary = result.Content.Shorten(SUMMARY_CHARACTERS).ReplaceLineEndings(" "),
            ToolId = result.ToolId,
            RunId = runId,
            StepId = stepId,
            Sources = result.Sources,
            Passages = result.Passages,
            WebAddressesFromTools = result.ReturnedWebAddresses,
        }, token);

        return new(material.Id, SHOWN_CHARACTERS, $"Read it with `{ToolSelectionRules.READ_MATERIAL_TOOL_ID}`, as far as your task needs it. It has {material.PageCount} pages, and what follows is the beginning of page 1.");
    }
}