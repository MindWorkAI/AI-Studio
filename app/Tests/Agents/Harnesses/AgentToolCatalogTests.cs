using AIStudio.Agents.Harnesses;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks that somebody decided about every tool of the app whether a role of an agent team may have it.
/// </summary>
/// <remarks>
/// An agent works where nobody watches. So a new tool must not reach one unnoticed, e.g., because it names no components
/// and is therefore visible in every one.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AgentToolCatalogTests : ToolRegistryTestBase
{
    /// <summary>
    /// The tools no role may have, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> TOOLS_WITHOUT_AGENTS = new(StringComparer.Ordinal)
    {
        [ToolSelectionRules.RENDER_CHART_TOOL_ID] = "It shows a chart in the chat, and nobody sees the chat of a run.",
        [ToolSelectionRules.SHOW_RESULT_TOOL_ID] = "It shows a stored result in the chat, and nobody sees the chat of a run.",
        [ToolSelectionRules.ASK_ABOUT_ATTACHED_IMAGE_TOOL_ID] = "It looks at images attached to a chat, and a task has no attachments.",
        [ToolSelectionRules.DELETE_MAILS_TOOL_ID] = "It asks before every single call, and a run cannot ask.",
        [ToolSelectionRules.RENAME_MAIL_FOLDER_TOOL_ID] = "It asks before every single call, and a run cannot ask.",
    };

    private IReadOnlyList<IToolImplementation> Tools => [..ToolsOfTheApp.CreateTools(this.SettingsManager, null!).Where(tool => tool.GetDefinition().Activation is not ToolActivation.HARNESS)];

    [Test]
    public void EveryToolOfTheAppIsEitherOpenToAgentsOrLeftOutForAReason()
    {
        var decided = AgentToolCatalog.RIGHTS_BY_TOOL_ID.Keys.Concat(TOOLS_WITHOUT_AGENTS.Keys);

        Assert.That(this.Tools.Select(tool => tool.GetDefinition().Id), Is.EquivalentTo(decided), "A new tool goes into AgentToolCatalog, with what it lets an agent do, or into the list of this test, with the reason why no agent may have it.");
    }

    [Test]
    public void TheAgentTeamSeesExactlyTheToolsOfTheCatalog()
    {
        var visible = this.Tools.Select(tool => tool.GetDefinition()).Where(definition => definition.VisibleIn.IsVisibleIn(AIStudio.Tools.Components.AGENT_MODE)).Select(definition => definition.Id);

        Assert.That(visible, Is.EquivalentTo(AgentToolCatalog.RIGHTS_BY_TOOL_ID.Keys), "A tool which names the components it is visible in also has to name AGENT_MODE when agents may have it, or to deny it there when they may not.");
    }

    [Test]
    public void AToolWhichSendsSomethingToStrangersSaysSo()
    {
        var toolsOfAgents = this.Tools.Where(tool => AgentToolCatalog.RIGHTS_BY_TOOL_ID.ContainsKey(tool.GetDefinition().Id)).ToList();
        var sending = toolsOfAgents.Where(tool => tool.OutboundData is ToolOutboundData.THIRD_PARTY_QUERIES or ToolOutboundData.MODEL_CHOSEN_ADDRESSES).Select(tool => tool.GetDefinition().Id);
        var saying = toolsOfAgents.Select(tool => tool.GetDefinition().Id).Where(toolId => AgentToolCatalog.RIGHTS_BY_TOOL_ID[toolId].HasFlag(AgentToolRights.SEARCHES_THE_WEB));

        Assert.That(saying, Is.EquivalentTo(sending), "The user reads the rights of a role before they start a team.");
    }

    [Test]
    public void NoToolOfAnAgentAsksBeforeEveryCall()
    {
        var asking = this.Tools
            .Where(tool => tool.ApprovalRequirement is ToolApprovalRequirement.EVERY_CALL)
            .Select(tool => tool.GetDefinition().Id);

        Assert.That(asking.Intersect(AgentToolCatalog.RIGHTS_BY_TOOL_ID.Keys), Is.Empty, "The model would see the tool, but no call of it could ever run.");
    }

    /// <summary>
    /// A team may only name what stands in this list, see AgentHarnessValidator.
    /// </summary>
    [Test]
    public void TheListOfControlToolsIsComplete()
    {
        var controlTools = ToolsOfTheApp.CreateTools(this.SettingsManager, null!).Select(tool => tool.GetDefinition()).Where(definition => definition.Activation is ToolActivation.HARNESS && definition.VisibleIn.IsVisibleIn(AIStudio.Tools.Components.AGENT_MODE)).Select(definition => definition.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(AgentControlTools.TOOL_IDS, Is.EquivalentTo(controlTools.Where(toolId => toolId is not ToolSelectionRules.SEARCH_TOOLS_TOOL_ID)));
            Assert.That(AgentControlTools.ENDING_TOOL_IDS, Is.SubsetOf(AgentControlTools.TOOL_IDS));
        }
    }

    [Test]
    public void TheRightsOfSeveralToolsAddUp()
    {
        var rights = AgentToolCatalog.RightsOf([ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.WEB_SEARCH_TOOL_ID, ToolSelectionRules.MOVE_MAILS_TOOL_ID, "tool_nobody_knows"]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rights, Is.EqualTo(AgentToolRights.SEARCHES_THE_WEB | AgentToolRights.READS_PRIVATE_CONTENT | AgentToolRights.CHANGES_CONTENT));
            Assert.That(AgentToolCatalog.RightsOf([]), Is.EqualTo(AgentToolRights.NONE));
        }
    }
}