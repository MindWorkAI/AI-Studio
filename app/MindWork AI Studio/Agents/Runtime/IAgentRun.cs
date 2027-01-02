using AIStudio.Agents.Sessions;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Agents.Runtime;

/// <summary>
/// One run of an agent team, as its control tools see it: whom they work for, and who does what the model asks for.
/// </summary>
/// <remarks>
/// A run sets itself as ChatThread.RuntimeToolHarness of its thread, where the control tools find it, see AgentControlTool.
/// They read and check what the model passes, and leave everything else to the run. Without a run, none of them is offered.
/// </remarks>
public interface IAgentRun : IToolHarness
{
    /// <summary>
    /// The session the run belongs to.
    /// </summary>
    public AgentSessionKey SessionKey { get; }
}