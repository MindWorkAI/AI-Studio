using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// Checks with which report a run of an agent team may end.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class SubmitReportToolTests : ControlToolTestBase
{
    private SubmitReportTool tool = null!;

    [SetUp]
    public void CreateTool() => this.tool = new(this.SettingsManager, this.Store);

    [Test]
    public async Task AReportArrivesAsTheModelWroteIt()
    {
        await this.AddMaterialAsync();
        var run = this.Run("search");
        var outcome = await this.CallAsync(this.tool, run, ReportOf("partial", $"Found it. {SUSPICIOUS_PASSAGE}", """["m1","m1"]"""));

        var report = run.SubmittedReports.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Is.EqualTo("""{"status":"submitted"}"""));
            Assert.That(report.Outcome, Is.EqualTo(AgentReportOutcome.PARTIAL));
            Assert.That(report.Summary, Is.EqualTo("In short."));
            Assert.That(report.Text, Is.EqualTo($"Found it. {SUSPICIOUS_PASSAGE}"), "The user may read it as it is; the run filters it before another model does.");
            Assert.That(report.MaterialIds, Is.EqualTo(new[] { "m1" }));
        }
    }

    [TestCase("search", "approved", "must be one of done, partial, failed")]
    [TestCase("review", "done", "must be one of approved, needs_changes")]
    public async Task ARoleEndsOnlyAsItsPlaceInTheFlowAllows(string roleId, string outcomeName, string refusal)
    {
        var run = this.Run(roleId);

        AssertRefused(await this.CallAsync(this.tool, run, ReportOf(outcomeName)), refusal);
        Assert.That(run.SubmittedReports, Is.Empty);
    }

    [Test]
    public async Task AReviewSaysWhereTheWorkGoes()
    {
        var run = this.Run("review");
        await this.CallAsync(this.tool, run, ReportOf("needs_changes"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.SubmittedReports.Single().Outcome, Is.EqualTo(AgentReportOutcome.NEEDS_CHANGES));
            Assert.That(await this.ResolveInstructionsAsync(this.tool, run), Does.Contain("`needs_changes`").And.Not.Contain("`partial`"));
            Assert.That(await this.ResolveInstructionsAsync(this.tool, this.Run("search")), Does.Contain("`partial`").And.Not.Contain("`needs_changes`"));
        }
    }

    /// <summary>
    /// The review is still open then, and comes only after this report.
    /// </summary>
    [Test]
    public async Task WorkIsDoneOnlyWhenEveryStepIs()
    {
        var run = this.Run("lead", AgentPlanStepStatus.DONE, AgentPlanStepStatus.IN_PROGRESS);

        AssertRefused(await this.CallAsync(this.tool, run, ReportOf("done")), "neither done nor skipped: 2.");
        await this.CallAsync(this.tool, run, ReportOf("partial"));
        run.Plan!.Steps[1].Status = AgentPlanStepStatus.SKIPPED;
        await this.CallAsync(this.tool, run, ReportOf("done"));

        Assert.That(run.SubmittedReports.Select(report => report.Outcome), Is.EqualTo(new[] { AgentReportOutcome.PARTIAL, AgentReportOutcome.DONE }));
    }

    /// <summary>
    /// Whoever does a single step knows nothing of the others.
    /// </summary>
    [Test]
    public async Task OtherStepsDoNotMatterToWhoeverDoesOne()
    {
        var run = this.Run("search", AgentPlanStepStatus.IN_PROGRESS, AgentPlanStepStatus.OPEN);
        await this.CallAsync(this.tool, run, ReportOf("done"));

        Assert.That(run.SubmittedReports, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AWrongArgumentIsRefused()
    {
        await this.AddMaterialAsync();
        var run = this.Run("search");

        AssertRefused(await this.CallAsync(this.tool, run, ReportOf("done", materialIds: """["m2"]""")), "names the material 'm2', but this task has none");
        AssertRefused(await this.CallAsync(this.tool, run, ReportOf("done", materialIds: "[1]")), "must be the ID of a material such as m1, but one was 1.");
        AssertRefused(await this.CallAsync(this.tool, run, ReportOf("done", materialIds: "\"m1\"")), "'material_ids' must be a list of IDs");
        AssertRefused(await this.CallAsync(this.tool, run, ReportOf("done", report: " ")), "'report'");
        AssertRefused(await this.CallAsync(this.tool, run, $$"""{"outcome":"done","summary":"{{new string('a', SubmitReportTool.MAX_SUMMARY_LENGTH + 1)}}","report":"All.","material_ids":[]}"""), "must be at most 1000 characters long, but had 1001");
        Assert.That(run.SubmittedReports, Is.Empty);
    }

    [Test]
    public async Task ACallSaysWhatItIsAbout()
    {
        var sentence = await this.DescribeAsync(this.tool, this.Run("search"), ReportOf("done"));

        Assert.That(sentence.Values.Single().Items.Single(), Is.EqualTo("In short."));
    }

    private Task AddMaterialAsync() => this.Store.AddAsync(this.Session, new(AgentMaterialKind.NOTE, "A title", "A text", ChatRestrictions.NONE));

    /// <summary>
    /// A run of a role, with a plan whose steps have these statuses and whose last step is the open review.
    /// </summary>
    private TestAgentRun Run(string roleId, params AgentPlanStepStatus[] statuses) => new(ToolSelectionRules.SUBMIT_REPORT_TOOL_ID)
    {
        RoleId = roleId,
        SessionKey = this.Session.Key,
        Plan = new()
        {
            Steps = [..statuses.Select((status, index) => new AgentPlanStep { Id = index + 1, RoleId = new("compute"), Status = status }), new AgentPlanStep { Id = statuses.Length + 1, RoleId = new("review") }],
        },
    };

    private static string ReportOf(string outcome, string report = "All of it.", string materialIds = "[]") => $$"""{"outcome":"{{outcome}}","summary":"In short.","report":"{{report}}","material_ids":{{materialIds}}}""";
}