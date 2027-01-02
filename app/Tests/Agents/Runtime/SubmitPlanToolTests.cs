using AIStudio.Agents.Harnesses;
using AIStudio.Tests.Agents.Harnesses;
using AIStudio.Tests.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// Checks which plans an agent team may have, before the user reads one.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class SubmitPlanToolTests : ControlToolTestBase
{
    private const string REVIEW_STEP = """{"title":"Check","role":"review","instructions":"Check everything.","depends_on":[],"is_search_request":false}""";

    private SubmitPlanTool tool = null!;

    [SetUp]
    public void CreateTool() => this.tool = new(this.SettingsManager, this.GuardService);

    [Test]
    public async Task APlanArrivesNumberedAndFiltered()
    {
        var run = Planning();
        var outcome = await this.CallAsync(this.tool, run, PlanOf($$"""{"title":"Look it up {{SUSPICIOUS_PASSAGE}}","role":"search","instructions":"Find the price. {{SUSPICIOUS_PASSAGE}}","depends_on":[],"is_search_request":true}""", StepOf("compute", "[1, 1]"), REVIEW_STEP));

        var plan = run.SubmittedPlans.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResultOf(outcome.Content)["step_count"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(plan.Goal, Is.EqualTo($"A report. {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(plan.ApprovedAt, Is.Null);
            Assert.That(plan.Steps.Select(step => step.Id), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(plan.Steps.Select(step => step.RoleId.Value), Is.EqualTo(new[] { "search", "compute", "review" }));
            Assert.That(plan.Steps.Select(step => step.IsSearchRequest), Is.EqualTo(new[] { true, false, false }));
            Assert.That(plan.Steps[0].Title, Is.EqualTo($"Look it up {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(plan.Steps[0].Instructions, Is.EqualTo($"Find the price. {FakeRuntime.REDACTION_MARKER}"), "The user approves exactly what the other models get.");
            Assert.That(plan.Steps[1].DependsOn, Is.EqualTo(new[] { 1 }));
        }
    }

    private static IEnumerable<TestCaseData> WrongPlans()
    {
        yield return Wrong("no step", PlanOf(), "must hold 1 to 30 steps, but held 0");
        yield return Wrong("too many steps", PlanOf([..Enumerable.Repeat(StepOf("compute"), SubmitPlanTool.MAX_STEPS), REVIEW_STEP]), "must hold 1 to 30 steps, but held 31");
        yield return Wrong("no goal", """{"goal":" ","steps":[]}""", "'goal'");
        yield return Wrong("a role which hands out work", PlanOf(StepOf("lead"), REVIEW_STEP), "Step 1: Argument 'role' must be one of search, compute, review");
        yield return Wrong("a step which needs a later one", PlanOf(StepOf("compute", "[2]"), StepOf("compute"), REVIEW_STEP), "Step 1: Every value of 'depends_on' must be the number of an earlier step, but one was 2.");
        yield return Wrong("a step which needs itself", PlanOf(StepOf("compute"), StepOf("compute", "[2]"), REVIEW_STEP), "Step 2: Every value of 'depends_on'");
        yield return Wrong("a search by somebody who cannot", PlanOf(StepOf("compute", isSearchRequest: true), REVIEW_STEP), "the role 'compute' cannot search outside AI Studio");
        yield return Wrong("a search which needs results", PlanOf(StepOf("compute"), StepOf("search", "[1]", isSearchRequest: true), REVIEW_STEP), "the step gets no results of other steps");
        yield return Wrong("no review", PlanOf(StepOf("compute")), "The plan must end with the work of `review`");
        yield return Wrong("nothing but a review", PlanOf(REVIEW_STEP), "The plan must end with the work of `review`");
        yield return Wrong("a review in between", PlanOf(REVIEW_STEP, StepOf("compute"), REVIEW_STEP), "no earlier step may belong to them");
    }

    [TestCaseSource(nameof(WrongPlans))]
    public async Task AWrongPlanIsRefused(string argumentsJson, string refusal)
    {
        var run = Planning();
        var outcome = await this.CallAsync(this.tool, run, argumentsJson);

        AssertRefused(outcome, refusal);
        Assert.That(run.SubmittedPlans, Is.Empty);
    }

    /// <summary>
    /// The model learns who is there, and nobody else: a role without its tools cannot work.
    /// </summary>
    [Test]
    public async Task TheModelKnowsTheRolesWhichCanWork()
    {
        var run = new TestAgentRun(ToolSelectionRules.SUBMIT_PLAN_TOOL_ID) { RoleId = "plan", Team = TestAgentRun.TeamWithout(ToolSelectionRules.WEB_SEARCH_TOOL_ID) };
        var instructions = await this.ResolveInstructionsAsync(this.tool, run);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RolesIn(await this.ResolveAsync(this.tool, Planning())), Is.EqualTo(new[] { "search", "compute", "review" }));
            Assert.That(RolesIn(await this.ResolveAsync(this.tool, run)), Is.EqualTo(new[] { "compute", "review" }));
            Assert.That(instructions, Does.Contain("`compute`: What it is there for.").And.Contain("Nobody in this team can search"));
            Assert.That(instructions, Does.Not.Contain("`search`"));
            Assert.That(await this.ResolveInstructionsAsync(this.tool, Planning()), Does.Contain("`search`").And.Not.Contain("Nobody in this team can search"));
        }
    }

    [Test]
    public async Task ATeamWithoutAReviewNeedsNone()
    {
        var team = TestTeams.Team(new()
            {
                Stations = [TestTeams.Task(), TestTeams.Station("plan"), TestTeams.Station("work"), TestTeams.Result()],
                Handovers = [TestTeams.Next(TestTeams.TASK, "plan"), TestTeams.Next("plan", "work"), TestTeams.Next("work", TestTeams.RESULT)],
            },
            TestTeams.Role("plan", controlToolIds: ToolSelectionRules.SUBMIT_PLAN_TOOL_ID), TestTeams.Role("work"));

        var run = new TestAgentRun(ToolSelectionRules.SUBMIT_PLAN_TOOL_ID) { RoleId = "plan", Team = AgentTeamReadiness.Of(team, areToolsEnabled: true, new HashSet<string>()) };
        await this.CallAsync(this.tool, run, PlanOf(StepOf("work")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.SubmittedPlans, Has.Count.EqualTo(1));
            Assert.That(await this.ResolveInstructionsAsync(this.tool, run), Does.Not.Contain("The plan ends with"));
        }
    }

    [Test]
    public async Task ACallNamesItsSteps()
    {
        var sentence = await this.DescribeAsync(this.tool, Planning(), PlanOf(StepOf("compute"), REVIEW_STEP));

        Assert.That(sentence.Values.Single().Items, Is.EqualTo(new[] { "A step", "Check" }));
    }

    private static TestAgentRun Planning() => new(ToolSelectionRules.SUBMIT_PLAN_TOOL_ID) { RoleId = "plan" };

    private static TestCaseData Wrong(string name, string argumentsJson, string refusal) => new TestCaseData(argumentsJson, refusal).SetArgDisplayNames(name);

    private static string PlanOf(params string[] steps) => $$"""{"goal":"A report. {{SUSPICIOUS_PASSAGE}}","steps":[{{string.Join(',', steps)}}]}""";

    private static string StepOf(string roleId, string dependsOn = "[]", bool isSearchRequest = false) => $$"""{"title":"A step","role":"{{roleId}}","instructions":"Do it.","depends_on":{{dependsOn}},"is_search_request":{{(isSearchRequest ? "true" : "false")}}}""";

    private static IEnumerable<string?> RolesIn(ToolFunctionDefinition function) =>
        function.Parameters.GetProperty("properties").GetProperty("steps").GetProperty("items").GetProperty("properties").GetProperty("role").GetProperty("enum").EnumerateArray().Select(value => value.GetString());
}