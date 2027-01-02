using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

namespace AIStudio.Tests.Agents.Runtime;

/// <summary>
/// Checks what an agent team may ask the user, and what it makes of the answer.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class AskUserToolTests : ControlToolTestBase
{
    private AskUserTool tool = null!;

    [SetUp]
    public void CreateTool() => this.tool = new(this.SettingsManager);

    [TestCase(" By price. ", """{"answer":"By price."}""")]
    [TestCase(" ", """{"answer":null}""")]
    [TestCase(null, """{"answer":null}""")]
    public async Task TheModelReadsTheAnswer(string? answer, string expectedResult)
    {
        var run = RunWith(answer);
        var outcome = await this.CallAsync(this.tool, run, """{"question":"How shall the list be sorted?","options":["By price","By date"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Is.EqualTo(expectedResult));
            Assert.That(run.Questions.Single().Text, Is.EqualTo("How shall the list be sorted?"));
            Assert.That(run.Questions.Single().Options, Is.EqualTo(new[] { "By price", "By date" }));
        }
    }

    [Test]
    public async Task AQuestionNeedsNoOptions()
    {
        var run = RunWith("Nothing.");
        await this.CallAsync(this.tool, run, """{"question":"What else?","options":[]}""");

        Assert.That(run.Questions.Single().Options, Is.Empty);
    }

    [TestCase("""{"question":"","options":[]}""", "'question'")]
    [TestCase("""{"question":"What else?"}""", "Missing required argument 'options'")]
    [TestCase("""{"question":"What else?","options":["Nothing"]}""", "must hold at least 2 different answers, or none")]
    [TestCase("""{"question":"What else?","options":["Nothing","Nothing"]}""", "must hold at least 2 different answers, or none")]
    [TestCase("""{"question":"What else?","options":["1","2","3","4","5","6","7"]}""", "must hold at most 6 values")]
    [TestCase("""{"question":"What else?","options":["One\nTwo","Three"]}""", "must be a single line")]
    public async Task AWrongQuestionIsRefused(string argumentsJson, string refusal)
    {
        var run = RunWith("Nothing.");

        AssertRefused(await this.CallAsync(this.tool, run, argumentsJson), refusal);
        Assert.That(run.Questions, Is.Empty);
    }

    [Test]
    public async Task ACallNamesTheQuestion()
    {
        var sentence = await this.DescribeAsync(this.tool, RunWith(null), """{"question":"What else?","options":[]}""");

        Assert.That(sentence.Values.Single().Items.Single(), Is.EqualTo("What else?"));
    }

    private static TestAgentRun RunWith(string? answer) => new(ToolSelectionRules.ASK_USER_TOOL_ID) { RoleId = "plan", Answer = answer };
}