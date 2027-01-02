using AIStudio.Agents.Sessions;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// Checks which steps of its plan an agent team may mark as done or leave out.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class UpdatePlanStepToolTests : ControlToolTestBase
{
    private UpdatePlanStepTool tool = null!;

    [SetUp]
    public void CreateTool() => this.tool = new(this.SettingsManager);

    [Test]
    public async Task AStepKeepsItsNewStatusAndTheReason()
    {
        var run = RunWith(AgentPlanStepStatus.IN_PROGRESS, AgentPlanStepStatus.OPEN, AgentPlanStepStatus.OPEN);
        var done = await this.CallAsync(this.tool, run, UpdateOf(1, "done"));
        await this.CallAsync(this.tool, run, UpdateOf(2, "skipped", " Nobody needs it. "));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(done.Content, Is.EqualTo("""{"step_id":1,"status":"done","remaining_step_ids":[2,3]}"""), "The review is not its business.");
            Assert.That(run.Plan!.Steps.Select(step => step.Status), Is.EqualTo(new[] { AgentPlanStepStatus.DONE, AgentPlanStepStatus.SKIPPED, AgentPlanStepStatus.OPEN, AgentPlanStepStatus.OPEN }));
            Assert.That(run.Plan.Steps[1].StatusReason, Is.EqualTo("Nobody needs it."));
        }
    }

    [TestCase(1, "done", "", "Step 1 is 'open', and from there it cannot become 'done'.")]
    [TestCase(1, "open", "", "Step 1 is 'open', and from there it cannot become 'open'.")]
    [TestCase(1, "in_progress", "", "'status' must be one of done, skipped, open")]
    [TestCase(1, "skipped", " ", "must say why the step is left out")]
    [TestCase(2, "skipped", "Nobody has time for it.", "which is the review")]
    [TestCase(3, "done", "", "there is no step 3")]
    public async Task AWrongUpdateIsRefused(int stepId, string status, string reason, string refusal)
    {
        var run = RunWith(AgentPlanStepStatus.OPEN);

        AssertRefused(await this.CallAsync(this.tool, run, UpdateOf(stepId, status, reason)), refusal);
        Assert.That(run.Plan!.Steps.Select(step => step.Status), Has.All.EqualTo(AgentPlanStepStatus.OPEN));
    }

    /// <summary>
    /// A step nobody worked on is never done, and only AI Studio says that somebody works on one.
    /// </summary>
    [TestCase(AgentPlanStepStatus.OPEN, new[] { AgentPlanStepStatus.SKIPPED })]
    [TestCase(AgentPlanStepStatus.IN_PROGRESS, new[] { AgentPlanStepStatus.OPEN, AgentPlanStepStatus.DONE, AgentPlanStepStatus.SKIPPED })]
    [TestCase(AgentPlanStepStatus.DONE, new[] { AgentPlanStepStatus.OPEN })]
    [TestCase(AgentPlanStepStatus.SKIPPED, new[] { AgentPlanStepStatus.OPEN })]
    public void AStatusHasOnlySomeSuccessors(AgentPlanStepStatus status, AgentPlanStepStatus[] successors)
    {
        Assert.That(Enum.GetValues<AgentPlanStepStatus>().Where(next => status.MayBecome(next)), Is.EquivalentTo(successors));
    }

    [Test]
    public async Task ACallNamesTheStep()
    {
        var sentence = await this.DescribeAsync(this.tool, RunWith(AgentPlanStepStatus.OPEN), UpdateOf(1, "skipped", "Nobody needs it."));

        Assert.That(sentence.Values.Single().Items.Single(), Is.EqualTo("Step number 1"));
    }

    /// <summary>
    /// A run with a plan whose steps have these statuses, and whose last step is the open review.
    /// </summary>
    private static TestAgentRun RunWith(params AgentPlanStepStatus[] statuses) => new(ToolSelectionRules.UPDATE_PLAN_STEP_TOOL_ID)
    {
        Plan = new()
        {
            Steps = [..statuses.Select((status, index) => new AgentPlanStep { Id = index + 1, Title = $"Step number {index + 1}", RoleId = new("compute"), Status = status }), new AgentPlanStep { Id = statuses.Length + 1, RoleId = new("review") }],
        },
    };

    private static string UpdateOf(int stepId, string status, string reason = "") => $$"""{"step_id":{{stepId}},"status":"{{status}}","reason":"{{reason}}"}""";
}