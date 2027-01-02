using System.Runtime.CompilerServices;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks that a tool call which needs confirmation runs only once the user confirmed it.
/// </summary>
/// <remarks>
/// A call which slips through without confirmation sends what the model wrote to a third party,
/// which is what the confirmation exists to prevent. A call which waits where nobody can answer
/// hangs the request instead. Both have to be ruled out, and an allowance for the chat has to
/// count only where the organization permits it.<br/><br/>
/// The user is played by the streaming event of the answer, which the loop fires once a call waits.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolApprovalTests : ToolRegistryTestBase
{
    private const string RESULT = "The search found three pages.";

    /// <summary>
    /// The collection of the tool, where a test needs one other than the tool itself.
    /// </summary>
    private const string COLLECTION_ID = "test_collection";

    /// <summary>
    /// Another tool of that collection.
    /// </summary>
    private const string OTHER_TOOL_ID = "other_test_tool";

    [Test]
    public async Task ADeclinedCallDoesNotRun()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero, "The user said no, so nothing may leave for the search engine.");
            Assert.That(run.Questions, Is.EqualTo(1));
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.DECLINED_BY_USER }), "The model learns why it got nothing, so it does not simply try again.");
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.DECLINED));
            Assert.That(run.Answer.ToolInvocations.Single().Approval, Is.EqualTo(ToolApprovalDecision.DECLINE), "The answer tells the user that they declined, not that nobody could confirm.");
            Assert.That(run.Answer.ToolInvocations.Single().StatusMessage, Is.Empty, "The message for the model stands as the result already; shown twice, it only clutters the trace.");
            Assert.That(run.Answer.PendingToolApproval, Is.Null, "Nothing waits anymore, so the buttons must go.");
        }
    }

    [Test]
    public async Task AConfirmedCallRunsAndTheNextOneAsksAgain()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(2), "A single confirmation holds for a single call.");
            Assert.That(run.Thread.ApprovedToolCollectionIds, Is.Empty);
            Assert.That(run.Answer.ToolInvocations.Select(invocation => invocation.Approval), Is.EqualTo(new[] { ToolApprovalDecision.RUN, ToolApprovalDecision.RUN }), "The answer keeps saying that the user allowed each call.");
        }
    }

    [Test]
    public async Task AnAllowanceForTheChatSparesLaterQuestions()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(1), "Allowed for the chat, the tool runs on without asking.");
            Assert.That(run.Thread.ApprovedToolCollectionIds, Is.EquivalentTo(new[] { TOOL_ID }));
            Assert.That(run.Answer.ToolInvocations.Select(invocation => invocation.Approval), Has.All.EqualTo(ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT), "Also the call which ran without asking says why it could.");
        }
    }

    [Test]
    public async Task AnAllowanceForTheChatCountsOnlyWhereTheOrganizationPermitsIt()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2, thread, mayApproveForWholeChat: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(2), "Neither an allowance given before nor one given now spares a question.");
            Assert.That(run.QuestionsOfferedTheAllowance, Is.False, "The button for the allowance must not even appear.");
            Assert.That(run.Thread.ApprovedToolCollectionIds, Is.EquivalentTo(new[] { TOOL_ID }), "Only the one from before is there, and it does not count.");
        }
    }

    [Test]
    public async Task ACallNobodyCanConfirmDoesNotRun()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.MODEL_CHOSEN_ADDRESSES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, new ChatThread { RuntimeAsksForToolApproval = false });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Questions, Is.Zero, "Nobody sees this thread, so a question would wait forever.");
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.DECLINED));
            Assert.That(run.Answer.ToolInvocations.Single().Approval, Is.EqualTo(ToolApprovalDecision.NONE), "Nobody declined: the user was never asked.");
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.NOBODY_TO_CONFIRM }));
        }
    }

    [Test]
    public async Task ACallNobodyCanConfirmRunsWhenItsToolWasAllowedBeforehand()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.MODEL_CHOSEN_ADDRESSES);
        var thread = new ChatThread { RuntimeAsksForToolApproval = false };
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The user allowed the tool before the batch started.");
            Assert.That(run.Questions, Is.Zero);
        }
    }

    [TestCase(ToolOutboundData.NONE)]
    [TestCase(ToolOutboundData.CONFIGURED_SERVICE)]
    public async Task AToolWhichKeepsItsDataInsideRunsWithoutAsking(ToolOutboundData outboundData)
    {
        var (tool, ran) = CountingTool(outboundData);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "Searching the wiki or the data sources sends nothing to strangers.");
            Assert.That(run.Questions, Is.Zero);
        }
    }

    [Test]
    public async Task AskingForEveryToolAsksAlsoForAToolWhichKeepsItsDataInside()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.CONFIGURED_SERVICE);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, mode: ToolApprovalMode.ASK_FOR_EVERY_TOOL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero, "The user wants to confirm every call, the search of the wiki included.");
            Assert.That(run.Questions, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task AUserWhoTrustsTheWebSearchIsNotAskedForIt()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, needs: new Dictionary<string, ToolApprovalNeed> { [TOOL_ID] = ToolApprovalNeed.NOT_REQUIRED });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The user decided that this search needs no confirmation, whatever its default.");
            Assert.That(run.Questions, Is.Zero);
        }
    }

    [Test]
    public async Task AToolWhichKeepsItsDataInsideAsksOnceItRequiresConfirmation()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.CONFIGURED_SERVICE);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, needs: new Dictionary<string, ToolApprovalNeed> { [TOOL_ID] = ToolApprovalNeed.REQUIRED });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero, "Where the mailboxes live with a provider in the cloud, the organization wants every search of them confirmed.");
            Assert.That(run.Questions, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task AnExemptCallRunsWithoutAsking()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.MODEL_CHOSEN_ADDRESSES, exemptsEveryCall: true);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The tool knows that this call carries nothing out.");
            Assert.That(run.Questions, Is.Zero);
        }
    }

    [Test]
    public async Task AskingForEveryToolAsksAlsoForAnExemptCall()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.MODEL_CHOSEN_ADDRESSES, exemptsEveryCall: true);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, mode: ToolApprovalMode.ASK_FOR_EVERY_TOOL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero, "Whoever wants to confirm every call means every call; a tool cannot talk them out of it.");
            Assert.That(run.Questions, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task NeverAskingRunsAToolWhichRequiresConfirmationWithoutAsking()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, new ChatThread { RuntimeAsksForToolApproval = false }, mode: ToolApprovalMode.NEVER_ASK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The user allowed every call which data protection permits, also where nobody could confirm one.");
            Assert.That(run.Questions, Is.Zero);
            Assert.That(run.Answer.ToolInvocations.Single().Approval, Is.EqualTo(ToolApprovalDecision.NONE), "Nobody was asked, so the answer claims no confirmation.");
        }
    }

    [TestCase(ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, ToolOutboundData.THIRD_PARTY_QUERIES, ExpectedResult = true)]
    [TestCase(ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, ToolOutboundData.CONFIGURED_SERVICE, ExpectedResult = false)]
    [TestCase(ToolApprovalMode.ASK_FOR_EVERY_TOOL, ToolOutboundData.NONE, ExpectedResult = true)]
    [TestCase(ToolApprovalMode.NEVER_ASK, ToolOutboundData.MODEL_CHOSEN_ADDRESSES, ExpectedResult = false)]
    public bool ARunOutOfSightAsksBeforehandForWhatTheModeWouldAskFor(ToolApprovalMode mode, ToolOutboundData outboundData) =>
        ToolApprovalRules.MayRequireApproval(ToolApprovalPolicy.DEFAULT with { Mode = mode }, TOOL_ID, CountingTool(outboundData).Tool);

    [TestCase(ToolOutboundData.THIRD_PARTY_QUERIES, ToolApprovalNeed.NOT_REQUIRED, ExpectedResult = false)]
    [TestCase(ToolOutboundData.CONFIGURED_SERVICE, ToolApprovalNeed.REQUIRED, ExpectedResult = true)]
    public bool ARunOutOfSightAsksBeforehandForWhatTheUserDecided(ToolOutboundData outboundData, ToolApprovalNeed need) =>
        ToolApprovalRules.MayRequireApproval(ToolApprovalPolicy.DEFAULT with { NeedByCollectionId = new Dictionary<string, ToolApprovalNeed> { [TOOL_ID] = need } }, TOOL_ID, CountingTool(outboundData).Tool);

    [TestCase(ToolApprovalRequirement.ALWAYS)]
    [TestCase(ToolApprovalRequirement.EVERY_CALL)]
    public void ARunOutOfSightAsksBeforehandForAToolWhichAlwaysAsks(ToolApprovalRequirement requirement)
    {
        var policy = ToolApprovalPolicy.DEFAULT with
        {
            Mode = ToolApprovalMode.NEVER_ASK,
            NeedByCollectionId = new Dictionary<string, ToolApprovalNeed> { [TOOL_ID] = ToolApprovalNeed.NOT_REQUIRED },
        };

        Assert.That(ToolApprovalRules.MayRequireApproval(policy, TOOL_ID, CountingTool(ToolOutboundData.NONE, requirement).Tool), Is.True, "The tool insists on being asked, whatever the user chose.");
    }

    [Test]
    public void NoSettingAsksAboutAToolWhichOnlyAHarnessOffers()
    {
        //
        // The collection of the tool requires confirmation as well, e.g., because an organization wrote its ID into the
        // settings by hand. Whoever leads a hidden run could still not answer:
        //
        var registry = this.CreateRegistry(
            new TestTool(Definition(activation: ToolActivation.HARNESS)) { OutboundData = ToolOutboundData.NONE },
            new TestTool(Definition(OTHER_TOOL_ID)) { OutboundData = ToolOutboundData.NONE });
        this.SettingsManager.ConfigurationData.Tools.UserToolApprovalByToolId[TOOL_ID] = nameof(ToolApprovalNeed.REQUIRED);

        using (Assert.EnterMultipleScope())
        {
            foreach (var mode in Enum.GetValues<ToolApprovalMode>())
            {
                this.SettingsManager.ConfigurationData.Tools.ToolApprovalMode = mode;
                var policy = ToolApprovalPolicy.From(this.SettingsManager, registry);

                Assert.That(Asks(policy, TOOL_ID), Is.False, $"{mode}: The tool only hands something to the run itself.");
                Assert.That(Asks(policy, OTHER_TOOL_ID), Is.EqualTo(mode is ToolApprovalMode.ASK_FOR_EVERY_TOOL), $"{mode}: Every other tool keeps its question.");
            }
        }

        return;

        bool Asks(ToolApprovalPolicy policy, string toolId)
        {
            var implementation = registry.GetImplementation(toolId)!;
            using var arguments = JsonDocument.Parse("{}");
            return ToolApprovalRules.MayRequireApproval(policy, toolId, implementation) || ToolApprovalRules.RequiresApproval(policy, toolId, implementation, arguments.RootElement, new());
        }
    }

    [Test]
    public void AToolOfAHarnessWhichInsistsOnAQuestionKeepsIt()
    {
        var policy = ToolApprovalPolicy.DEFAULT with { HarnessToolIds = new HashSet<string>(StringComparer.Ordinal) { TOOL_ID } };

        Assert.That(ToolApprovalRules.MayRequireApproval(policy, TOOL_ID, CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS).Tool), Is.True, "Only the settings step back. What the tool itself demands stays.");
    }

    [Test]
    public async Task AToolWhichAlwaysAsksAsksAlsoWhenTheUserChoseNeverToBeAsked()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS);
        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, mode: ToolApprovalMode.NEVER_ASK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero, "Neither the user nor the organization can switch the question off for this tool.");
            Assert.That(run.Questions, Is.EqualTo(1));
            Assert.That(run.QuestionsSaidTheToolAlwaysAsks, Is.True, "The user chose never to be asked, so the question says why it comes all the same.");
        }
    }

    [Test]
    public async Task AToolWhichAlwaysAsksMayStillBeAllowedForTheChat()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2, mode: ToolApprovalMode.NEVER_ASK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(1), "Asking always means asking in every mode, not asking for every call.");
            Assert.That(run.QuestionsOfferedTheAllowance, Is.True);
        }
    }

    [Test]
    public async Task AnAllowanceForTheChatOfAToolWhichAlwaysAsksHoldsOnlyForThatTool()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2, collectionId: COLLECTION_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(1), "Allowed for the chat, the tool runs on without asking.");
            Assert.That(run.Thread.ApprovedToolIds, Is.EquivalentTo(new[] { TOOL_ID }));
            Assert.That(run.Thread.ApprovedToolCollectionIds, Is.Empty, "Whoever lets the AI find files has not let it read them, so the other tools of the collection still ask.");
        }
    }

    [Test]
    public async Task AToolWhichAlwaysAsksAsksAlsoWhenAnotherToolOfItsCollectionWasAllowedForTheChat()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS);
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolIds.Add(OTHER_TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, thread, collectionId: COLLECTION_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Questions, Is.EqualTo(1), "The allowance names another tool of the collection, not this one.");
        }
    }

    [Test]
    public async Task AToolWhichAlwaysAsksRunsOutOfSightWhenItsCollectionWasAllowedBeforehand()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS);
        var thread = new ChatThread { RuntimeAsksForToolApproval = false };
        thread.ApprovedToolCollectionIds.Add(COLLECTION_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, thread, collectionId: COLLECTION_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The user allowed the collection before the run started, see ToolRunConsentService.");
            Assert.That(run.Questions, Is.Zero);
        }
    }

    [Test]
    public async Task AnAllowanceForTheChatOfAToolWhichFollowsTheModeHoldsForItsCollection()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2, collectionId: COLLECTION_ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Thread.ApprovedToolCollectionIds, Is.EquivalentTo(new[] { COLLECTION_ID }));
            Assert.That(run.Thread.ApprovedToolIds, Is.Empty);
        }
    }

    [Test]
    public async Task AToolWhichAsksForEveryCallIgnoresAnAllowanceForTheChat()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, ToolApprovalRequirement.EVERY_CALL);
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(2), "Neither an allowance given before nor one given now spares a question.");
            Assert.That(run.QuestionsOfferedTheAllowance, Is.False, "The button for the allowance must not even appear.");
            Assert.That(run.Answer.ToolInvocations.Select(invocation => invocation.Approval), Has.All.EqualTo(ToolApprovalDecision.RUN), "The answer must not claim an allowance which did not count.");
        }
    }

    [Test]
    public async Task AToolWhichAsksForEveryCallNeverRunsOutOfSight()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.EVERY_CALL);
        var thread = new ChatThread { RuntimeAsksForToolApproval = false };
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, thread, mode: ToolApprovalMode.NEVER_ASK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero, "Not even an allowance given before the run counts for this tool.");
            Assert.That(run.Questions, Is.Zero);
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.NOBODY_TO_CONFIRM }));
        }
    }

    [Test]
    public async Task ARaisedCallAsksAlthoughItsToolWasAllowedForTheChat()
    {
        var confirmed = new List<ToolApprovalRequirement>();
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, requireForCall: (_, _) => ToolApprovalRequirement.EVERY_CALL, confirmed: confirmed);
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolIds.Add(TOOL_ID);
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(2), "The user allowed the tool to create files, say, not to overwrite one.");
            Assert.That(run.QuestionsOfferedTheAllowance, Is.False, "The button for the allowance must not even appear.");
            Assert.That(run.QuestionsSaidTheyComeEveryTime, Is.True, "Without the sentence, the question seems to have forgotten the allowance.");
            Assert.That(run.Answer.ToolInvocations.Select(invocation => invocation.Approval), Has.All.EqualTo(ToolApprovalDecision.RUN), "The answer must not claim an allowance which did not count.");
            Assert.That(confirmed, Has.All.EqualTo(ToolApprovalRequirement.EVERY_CALL), "The tool learns what the user confirmed.");
        }
    }

    [Test]
    public async Task ACallWhichIsNotRaisedRunsWithTheAllowanceOfItsTool()
    {
        var confirmed = new List<ToolApprovalRequirement>();
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, requireForCall: (_, _) => ToolApprovalRequirement.ALWAYS, confirmed: confirmed);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(run.Questions, Is.EqualTo(1));
            Assert.That(run.QuestionsSaidTheyComeEveryTime, Is.False);
            Assert.That(run.Thread.ApprovedToolIds, Is.EquivalentTo(new[] { TOOL_ID }));
            Assert.That(confirmed, Is.EqualTo(new[] { ToolApprovalRequirement.ALWAYS, ToolApprovalRequirement.ALWAYS }), "The call which ran without a question must not pass for one the user confirmed by itself.");
        }
    }

    [Test]
    public async Task ARaisedCallNeverRunsOutOfSightAlthoughItsToolWasAllowedBeforehand()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, requireForCall: (_, _) => ToolApprovalRequirement.EVERY_CALL);
        var thread = new ChatThread { RuntimeAsksForToolApproval = false };
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, thread, mode: ToolApprovalMode.NEVER_ASK);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Questions, Is.Zero);
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.NOBODY_TO_CONFIRM_THIS_CALL }), "The model may still use the tool for calls which are not raised.");
        }
    }

    [Test]
    public async Task ASingleCallCannotLowerTheRequirementOfItsTool()
    {
        var (always, alwaysRan) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, requireForCall: (_, _) => ToolApprovalRequirement.BY_MODE);
        var alwaysRun = await this.RunAsync(always, ToolApprovalDecision.DECLINE, calls: 1, mode: ToolApprovalMode.NEVER_ASK);

        var (everyCall, everyCallRan) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.EVERY_CALL, requireForCall: (_, _) => ToolApprovalRequirement.ALWAYS);
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolCollectionIds.Add(TOOL_ID);
        var everyCallRun = await this.RunAsync(everyCall, ToolApprovalDecision.DECLINE, calls: 1, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(alwaysRan(), Is.Zero);
            Assert.That(alwaysRun.QuestionsSaidTheToolAlwaysAsks, Is.True);
            Assert.That(everyCallRan(), Is.Zero);
            Assert.That(everyCallRun.QuestionsOfferedTheAllowance, Is.False);
        }
    }

    [Test]
    public async Task ACallWhoseRequirementCannotBeFoundOutHasToBeConfirmed()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, requireForCall: (_, _) => throw new IOException("The folder does not answer."));
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Questions, Is.EqualTo(1), "Nobody knows what the call would do, so no allowance counts.");
            Assert.That(run.QuestionsOfferedTheAllowance, Is.False);
        }
    }

    [Test]
    public async Task ACallWhoseArgumentsTheToolRefusesKeepsTheRequirementOfItsTool()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, requireForCall: (_, _) => throw new ArgumentException("There is no path."));
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.ApprovedToolIds.Add(TOOL_ID);

        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The run refuses the call itself, so a question would only cost a click.");
            Assert.That(run.Questions, Is.Zero);
        }
    }

    [TestCase(ToolApprovalRequirement.BY_MODE)]
    [TestCase(ToolApprovalRequirement.ALWAYS)]
    [TestCase(ToolApprovalRequirement.EVERY_CALL)]
    public async Task ACallWhoseArgumentsTheToolRefusesAsksNobodyAndTheModelLearnsWhy(ToolApprovalRequirement requirement)
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, requirement, describe: (_, _) => throw new ArgumentException("Argument 'rows' must be a list."));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1);

        var trace = run.Answer.ToolInvocations.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Questions, Is.Zero, "There is nothing to decide about a call which never runs.");
            Assert.That(ran(), Is.Zero, "Nobody confirmed the call, so it must not start, not even to fail.");
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { "Tool execution failed: Argument 'rows' must be a list." }), "The model can correct the call by itself.");
            Assert.That(run.Adapter.RecordedErrors, Is.EqualTo(new[] { true }));
            Assert.That(trace.Status, Is.EqualTo(ToolInvocationTraceStatus.ERROR));
            Assert.That(trace.WasExecuted, Is.False);
            Assert.That(trace.Approval, Is.EqualTo(ToolApprovalDecision.NONE), "Nobody was asked, so the answer claims neither a permission nor a refusal of the user.");
        }
    }

    [Test]
    public async Task ACallTheToolDoesNotAllowAsksNobodyAndTheModelLearnsWhy()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS, describe: (_, _) => throw new ToolExecutionBlockedException("The file 'Größe.md' exists already.", "EXISTS"));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Questions, Is.Zero);
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { """{"error":{"code":"EXISTS","message":"The file 'Größe.md' exists already."}}""" }));
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
        }
    }

    [Test]
    public async Task ACallOfAToolWhichMayNotRunAnymoreAsksNobody()
    {
        var (gone, goneRan) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        gone.IsAvailable = false;
        var goneRun = await this.RunAsync(gone, ToolApprovalDecision.RUN, calls: 1);

        var (search, searchRan) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        thread.RequireOutboundDataRestriction(new OutboundDataRequirement(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "3f2b8c1d-6e4a-4b7f-9c2d-8a1e5f6b7c3d"));
        var searchRun = await this.RunAsync(search, ToolApprovalDecision.RUN, calls: 1, thread);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goneRun.Questions, Is.Zero);
            Assert.That(goneRan(), Is.Zero);
            Assert.That(goneRun.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
            Assert.That(searchRun.Questions, Is.Zero, "The chat read a mail in the meantime, so no confirmation could let the search run.");
            Assert.That(searchRan(), Is.Zero);
            Assert.That(searchRun.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
        }
    }

    [Test]
    public async Task ACallRefusedWithoutAQuestionCountsTowardsTheLimit()
    {
        var (tool, _) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: (_, _) => throw new ArgumentException("Argument 'rows' must be a list."));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: ToolSelectionRules.MAX_TOOL_CALLS + 5);

        Assert.That(run.Answer.ToolInvocations, Has.Count.EqualTo(ToolSelectionRules.MAX_TOOL_CALLS), "A model which never gets its arguments right must not try forever.");
    }

    [Test]
    public async Task ACallNobodyCanConfirmSaysSoAlsoWhenItsToolWouldRefuseIt()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: (_, _) => throw new ArgumentException("Argument 'rows' must be a list."));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, new ChatThread { RuntimeAsksForToolApproval = false });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.NOBODY_TO_CONFIRM }), "Correcting the arguments would not help the model here.");
        }
    }

    [Test]
    public async Task AChangeWhichRaisesTheCallTakesTheAllowanceAway()
    {
        const string CHANGED = """{"query":"chosen by the user"}""";
        var confirmed = new List<ToolApprovalRequirement>();
        var (tool, ran) = CountingTool(
            ToolOutboundData.NONE,
            ToolApprovalRequirement.ALWAYS,
            adjust: (_, _) => Adjustment(ToolCallAdjustmentResult.Adjusted(CHANGED)),
            requireForCall: (arguments, _) => arguments.TryGetProperty("query", out var _) ? ToolApprovalRequirement.EVERY_CALL : ToolApprovalRequirement.ALWAYS,
            confirmed: confirmed);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 1, adjustTo: "a folder which holds such a file");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1));
            Assert.That(run.QuestionsOfferedTheAllowance, Is.True, "Before the change, the call only created something.");
            Assert.That(run.Thread.ApprovedToolIds, Is.Empty, "The user answered the changed call, for which no allowance counts.");
            Assert.That(run.Answer.ToolInvocations.Single().Approval, Is.EqualTo(ToolApprovalDecision.RUN));
            Assert.That(confirmed, Is.EqualTo(new[] { ToolApprovalRequirement.EVERY_CALL }));
        }
    }

    [Test]
    public async Task AToolWhichFollowsTheModeIsNotAskedAboutSingleCalls()
    {
        var asked = false;
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, requireForCall: (_, _) =>
        {
            asked = true;
            return ToolApprovalRequirement.EVERY_CALL;
        });

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(2));
            Assert.That(asked, Is.False, "The settings promise that such a tool never insists, and the consent before a run relies on it.");
            Assert.That(run.Questions, Is.EqualTo(1));
        }
    }

    [Test]
    public void StoppingWhileACallWaitsStopsTheRequest()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);
        using var cancellation = new CancellationTokenSource();
        var answer = new ContentText();
        answer.StreamingEvent = async () =>
        {
            // The loop asks while the test runs it, before the test leaves the scope of the source:
            // ReSharper disable once AccessToDisposedClosure
            if (answer.PendingToolApproval is { IsAnswered: false })
                await cancellation.CancelAsync();
        };

        var context = this.Context(tool, new ChatThread { RuntimeAsksForToolApproval = true }, answer, mayApproveForWholeChat: true);

        using (Assert.EnterMultipleScope())
        {
            // NUnit runs the request right here, before the test leaves the scope of the source:
            // ReSharper disable once AccessToDisposedClosure
            Assert.That(async () => await Drain(new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(new CallingAdapter(calls: 1), context, cancellation.Token)), Throws.InstanceOf<OperationCanceledException>());
            Assert.That(ran(), Is.Zero);
            Assert.That(answer.PendingToolApproval, Is.Null, "A request left behind would keep showing buttons nobody can use.");
        }
    }

    [Test]
    public async Task TheQuestionSaysWhatTheCallIsAboutToDo()
    {
        var described = new ToolCallDescription([new ToolCallSentence("The AI wants to look up '{0}'.", [ToolCallValue.Of("tax rates")])]);
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: (_, _) => described);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1));
            Assert.That(run.Descriptions, Is.EqualTo(new[] { described }));
        }
    }

    [Test]
    public async Task AToolWhichDescribesNothingIsAskedAboutAllTheSame()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1));
            Assert.That(run.Descriptions.Select(description => description.Sentences.Single().Template), Is.EqualTo(new[] { "The AI wants to call the tool without any details." }), "The model sent no arguments, and the question says so.");
        }
    }

    /// <remarks>
    /// More may fit the arguments by the time the user answers, so the tool keeps to what it found when describing the call.
    /// </remarks>
    [Test]
    public async Task TheRunLearnsWhatTheUserConfirmed([Values] bool wasAdjusted)
    {
        const string CHANGED = """{"query":"chosen by the user"}""";
        var calls = new List<ProposedToolCall?>();
        var (tool, _) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: DescribeWithScope, adjust: (_, _) => Adjustment(ToolCallAdjustmentResult.Adjusted(CHANGED)), confirmedCalls: calls);
        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, adjustTo: wasAdjusted ? "another folder" : null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Single()?.Description, Is.SameAs(run.Descriptions.Single()));
            Assert.That((calls.Single()?.Description.Scope as QueryScope)?.ArgumentsJson, Is.EqualTo(wasAdjusted ? CHANGED : "{}"));
        }
    }

    [Test]
    public async Task ARunNobodyWasAskedAboutKnowsOfNoConfirmation()
    {
        var calls = new List<ProposedToolCall?>();
        var (askedOnce, _) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, ToolApprovalRequirement.ALWAYS, describe: DescribeWithScope, confirmedCalls: calls);
        await this.RunAsync(askedOnce, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT, calls: 2);
        var (neverAsked, _) = CountingTool(ToolOutboundData.NONE, describe: DescribeWithScope, confirmedCalls: calls);
        await this.RunAsync(neverAsked, ToolApprovalDecision.RUN, calls: 1);

        Assert.That(calls.Select(call => call is not null), Is.EqualTo(new[] { true, false, false }), "Only the first call was shown to the user. The allowance for the chat covers the second one, and the last tool follows the mode.");
    }

    /// <remarks>
    /// The user then saw nothing but the arguments, which a tool can tell by the missing scope.
    /// </remarks>
    [Test]
    public async Task ACallItsToolCouldNotDescribeHasNoScope()
    {
        var calls = new List<ProposedToolCall?>();
        var (tool, _) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: (_, _) => throw new InvalidOperationException("The index does not answer."), confirmedCalls: calls);
        await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Single(), Is.Not.Null);
            Assert.That(calls.Single()?.Description.Scope, Is.Null);
        }
    }

    [Test]
    public void ReadWebPageExemptsOnlyAnAddressTheModelWasGiven()
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);
        var thread = new ChatThread();
        thread.RuntimeWebAddressesFromTools.Add(WebAddresses.CreateRequestKey(new Uri("https://wiki.example.org/display/HR/Handbook")));

        using var foundByTheWikiSearch = JsonDocument.Parse("""{"url":"https://wiki.example.org/display/HR/Handbook"}""");
        using var madeUp = JsonDocument.Parse("""{"url":"https://attacker.example/?salary=secret"}""");
        using var broken = JsonDocument.Parse("""{"url":42}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tool.IsCallExemptFromApproval(foundByTheWikiSearch.RootElement, thread), Is.True, "The wiki search runs without asking, and so does opening what it found.");
            Assert.That(tool.IsCallExemptFromApproval(madeUp.RootElement, thread), Is.False, "The address alone can carry data out.");
            Assert.That(tool.IsCallExemptFromApproval(broken.RootElement, thread), Is.False, "What cannot be read is asked about.");
        }
    }

    [Test]
    public async Task ACallTheUserChangedRunsWithTheChangedArgumentsAndTheModelLearnsSo()
    {
        const string CHANGED = """{"query":"chosen by the user"}""";
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: DescribeQuery, adjust: (_, _) => Adjustment(ToolCallAdjustmentResult.Adjusted(CHANGED)));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, adjustTo: "another folder");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1));
            Assert.That(run.Refusals, Is.Empty);
            Assert.That(run.Descriptions.Single().Sentences.Single().Values.Single().Items, Is.EqualTo(new[] { "chosen by the user" }), "The user confirms the changed call, so the confirmation describes it.");
            Assert.That(run.Answer.ToolInvocations.Single().Arguments, Is.EqualTo(new Dictionary<string, string> { ["query"] = "chosen by the user" }), "The trace shows what ran.");
            Assert.That(run.Answer.ToolInvocations.Single().Approval, Is.EqualTo(ToolApprovalDecision.RUN));
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.WithArgumentsChangedByUser(CHANGED, RESULT) }), "Without the sentence, the model would take the result for the answer to the arguments it sent.");
            Assert.That(run.Adapter.RecordedResults.Single(), Does.StartWith("The user changed this tool call before it ran. It ran with these arguments instead of the ones you sent: " + CHANGED));
        }
    }

    [Test]
    public async Task AChangeTheToolRefusesLeavesTheCallAsTheModelSentIt()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, describe: DescribeQuery, adjust: (_, _) => Adjustment(ToolCallAdjustmentResult.Refused("The exclusion list leaves out this folder.")));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, adjustTo: "Finanzen");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1));
            Assert.That(run.Refusals, Is.EqualTo(new[] { "The exclusion list leaves out this folder." }), "The user learns why the call stays as it was.");
            Assert.That(run.Descriptions.Single().Sentences.Single().Values.Single().Items, Is.EqualTo(new[] { "nothing" }));
            Assert.That(run.Answer.ToolInvocations.Single().Arguments, Is.Empty);
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { RESULT }), "Nothing changed, so the model reads nothing about a change.");
        }
    }

    [Test]
    public async Task AChangedCallTheToolRefusesLeavesTheCallAsTheModelSentIt()
    {
        var (tool, ran) = CountingTool(
            ToolOutboundData.THIRD_PARTY_QUERIES,
            describe: (arguments, context) => arguments.TryGetProperty("query", out var _) ? throw new ToolExecutionBlockedException("The file exists already in this folder.", "EXISTS") : DescribeQuery(arguments, context),
            adjust: (_, _) => Adjustment(ToolCallAdjustmentResult.Adjusted("""{"query":"chosen by the user"}""")));

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, adjustTo: "a folder which holds such a file");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.EqualTo(1), "The user confirmed the call as the model sent it.");
            Assert.That(run.Refusals, Is.EqualTo(new[] { "The file exists already in this folder." }), "The user learns why the call stays as it was.");
            Assert.That(run.Descriptions.Single().Sentences.Single().Values.Single().Items, Is.EqualTo(new[] { "nothing" }));
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { RESULT }), "Nothing changed, so the model reads nothing about a change.");
        }
    }

    [Test]
    public async Task DecliningAChangedCallRunsNothing()
    {
        var (tool, ran) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES, adjust: (_, _) => Adjustment(ToolCallAdjustmentResult.Adjusted("""{"query":"chosen by the user"}""")));

        var run = await this.RunAsync(tool, ToolApprovalDecision.DECLINE, calls: 1, adjustTo: "another folder");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran(), Is.Zero);
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { ToolApprovalRules.DECLINED_BY_USER }));
        }
    }

    [Test]
    public async Task AToolWhichOffersNoChangeShowsNone()
    {
        var (tool, _) = CountingTool(ToolOutboundData.THIRD_PARTY_QUERIES);

        var run = await this.RunAsync(tool, ToolApprovalDecision.RUN, calls: 1, adjustTo: "another folder");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adjustments, Is.EqualTo(new ToolCallAdjustment?[] { null }));
            Assert.That(run.Adapter.RecordedResults, Is.EqualTo(new[] { RESULT }), "A change nobody may make changes nothing.");
        }
    }

    [Test]
    public async Task AnAnswerGivenWhileAChangeIsCheckedCountsForTheCallTheUserSaw()
    {
        var check = new TaskCompletionSource<ToolCallAdjustmentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var original = new ProposedToolCall("{}", ToolApprovalRequirement.ALWAYS, new ToolCallDescription([new ToolCallSentence("The AI wants to look up nothing.")]), new ToolCallAdjustment
        {
            Kind = ToolCallAdjustmentKind.FOLDER,
            ApplyAsync = _ => check.Task,
        });

        var request = new ToolApprovalRequest
        {
            ToolName = TOOL_ID,
            ToolIcon = string.Empty,
            Call = original,
            ProposeChangedCallAsync = argumentsJson => Task.FromResult(ToolCallProposal.ToConfirm(new ProposedToolCall(argumentsJson, ToolApprovalRequirement.ALWAYS, new ToolCallDescription([new ToolCallSentence("The AI wants to look up something else.")]), null))),
            Policy = ToolApprovalPolicy.DEFAULT,
        };

        var adjusting = request.AdjustAsync("another folder");
        request.Answer(ToolApprovalDecision.RUN);
        check.SetResult(ToolCallAdjustmentResult.Adjusted("""{"query":"chosen by the user"}"""));
        var refusal = await adjusting;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Is.Null);
            Assert.That(request.WasAdjusted, Is.False, "The user allowed the call they saw, not one they never saw.");
            Assert.That(request.Call, Is.SameAs(original));
        }
    }

    /// <summary>
    /// What a call works on: here, simply its arguments.
    /// </summary>
    private sealed record QueryScope(string ArgumentsJson) : IToolCallScope;

    private static ToolCallDescription DescribeWithScope(JsonElement arguments, ToolCallDescriptionContext context) => DescribeQuery(arguments, context) with { Scope = new QueryScope(arguments.GetRawText()) };

    /// <summary>
    /// Describes a call by its query, so that a test can tell which call the user confirmed.
    /// </summary>
    private static ToolCallDescription DescribeQuery(JsonElement arguments, ToolCallDescriptionContext _) =>
        new([new ToolCallSentence("The AI wants to look up '{0}'.", [ToolCallValue.Of(arguments.TryGetProperty("query", out var query) ? query.GetString() ?? "nothing" : "nothing")])]);

    /// <summary>
    /// Lets the user choose another folder, which the tool answers with the given result.
    /// </summary>
    private static ToolCallAdjustment Adjustment(ToolCallAdjustmentResult result) => new()
    {
        Kind = ToolCallAdjustmentKind.FOLDER,
        ApplyAsync = _ => Task.FromResult(result),
    };

    private static (TestTool Tool, Func<int> Ran) CountingTool(ToolOutboundData outboundData, ToolApprovalRequirement requirement = ToolApprovalRequirement.BY_MODE, bool exemptsEveryCall = false, Func<JsonElement, ToolCallDescriptionContext, ToolCallDescription?>? describe = null, Func<JsonElement, ToolCallDescriptionContext, ToolCallAdjustment?>? adjust = null, Func<JsonElement, ToolCallDescriptionContext, ToolApprovalRequirement>? requireForCall = null, List<ToolApprovalRequirement>? confirmed = null, List<ProposedToolCall?>? confirmedCalls = null)
    {
        var count = 0;
        var tool = new TestTool(Definition(), execute: context =>
        {
            count++;
            confirmed?.Add(context.ConfirmedRequirement);
            confirmedCalls?.Add(context.ConfirmedCall);
            return new ToolExecutionResult { TextContent = RESULT };
        })
        {
            OutboundData = outboundData,
            ApprovalRequirement = requirement,
            ExemptsEveryCallFromApproval = exemptsEveryCall,
            Describe = describe,
            Adjust = adjust,
            RequireForCall = requireForCall,
        };

        return (tool, () => count);
    }

    /// <summary>
    /// Runs the loop with a model which calls the tool, and a user who answers every question alike.
    /// </summary>
    /// <param name="tool">The tool the model calls.</param>
    /// <param name="decision">What the user answers to every question.</param>
    /// <param name="calls">How many times the model calls the tool, one call per round.</param>
    /// <param name="thread">The chat; when left out, one whose user can answer.</param>
    /// <param name="mayApproveForWholeChat">Whether the organization lets the user allow a tool for the chat.</param>
    /// <param name="mode">How much the user wants to be asked.</param>
    /// <param name="needs">What the user and the organization decided per collection; when left out, nothing.</param>
    /// <param name="adjustTo">What the user chooses on the confirmation before answering, such as a folder; null to change nothing.</param>
    /// <param name="collectionId">The collection of the tool; when left out, the tool forms one of its own.</param>
    private async Task<Run> RunAsync(TestTool tool, ToolApprovalDecision decision, int calls, ChatThread? thread = null, bool mayApproveForWholeChat = true, ToolApprovalMode mode = ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, IReadOnlyDictionary<string, ToolApprovalNeed>? needs = null, string? adjustTo = null, string? collectionId = null)
    {
        thread ??= new ChatThread { RuntimeAsksForToolApproval = true };
        var answer = new ContentText();
        var adapter = new CallingAdapter(calls);
        var questions = 0;
        var offeredTheAllowance = false;
        var saidTheToolAlwaysAsks = false;
        var saidTheyComeEveryTime = false;
        var descriptions = new List<ToolCallDescription>();
        var adjustments = new List<ToolCallAdjustment?>();
        var refusals = new List<string>();
        answer.StreamingEvent = async () =>
        {
            if (answer.PendingToolApproval is { IsAnswered: false } request)
            {
                questions++;
                offeredTheAllowance |= request.MayApproveForWholeChat;
                saidTheToolAlwaysAsks |= request.AsksInEveryMode;
                saidTheyComeEveryTime |= request.AsksEveryTime;
                adjustments.Add(request.Call.Adjustment);
                if (adjustTo is not null && await request.AdjustAsync(adjustTo) is { } refusal)
                    refusals.Add(refusal);

                // What the user saw when answering:
                descriptions.Add(request.Description);
                request.Answer(decision);
            }
        };

        await Drain(new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(adapter, this.Context(tool, thread, answer, mayApproveForWholeChat, mode, needs, collectionId)));
        return new Run(adapter, answer, thread, questions, offeredTheAllowance, saidTheToolAlwaysAsks, saidTheyComeEveryTime, descriptions, adjustments, refusals);
    }

    private ToolCallingLoopContext Context(TestTool tool, ChatThread thread, ContentText answer, bool mayApproveForWholeChat, ToolApprovalMode mode = ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, IReadOnlyDictionary<string, ToolApprovalNeed>? needs = null, string? collectionId = null) => new()
    {
        ChatThread = thread,
        Offer = OfferOf(tool),
        ToolExecutor = this.CreateToolExecutor(),
        Provider = new NoProvider(),
        CurrentAssistantContent = answer,
        ProviderInstanceName = "Test provider",
        ProviderType = LLMProviders.NONE,
        ModelId = "test-model",
        ToolApproval = ToolApprovalPolicy.DEFAULT with
        {
            Mode = mode,
            MayApproveForWholeChat = mayApproveForWholeChat,
            NeedByCollectionId = needs ?? ToolApprovalPolicy.DEFAULT.NeedByCollectionId,
            GetCollectionId = collectionId is null ? ToolApprovalPolicy.DEFAULT.GetCollectionId : toolId => toolId is TOOL_ID or OTHER_TOOL_ID ? collectionId : toolId
        },
    };

    private static async Task Drain(IAsyncEnumerable<ContentStreamChunk> chunks)
    {
        await foreach (var _ in chunks)
        {
        }
    }

    private sealed record Run(CallingAdapter Adapter, ContentText Answer, ChatThread Thread, int Questions, bool QuestionsOfferedTheAllowance, bool QuestionsSaidTheToolAlwaysAsks, bool QuestionsSaidTheyComeEveryTime, IReadOnlyList<ToolCallDescription> Descriptions, IReadOnlyList<ToolCallAdjustment?> Adjustments, IReadOnlyList<string> Refusals);

    /// <summary>
    /// A model which calls the test tool once per round, as many rounds as it is told, and then answers.
    /// </summary>
    private sealed class CallingAdapter(int calls) : IToolCallingProviderAdapter
    {
        private int round;

        /// <summary>
        /// The tool results the loop handed back, in the order it did.
        /// </summary>
        public List<string> RecordedResults { get; } = [];

        /// <summary>
        /// Whether each of them told the model that the call failed.
        /// </summary>
        public List<bool> RecordedErrors { get; } = [];

        /// <inheritdoc />
        public IReadOnlyList<string> RecordedRequestTexts => [];

        /// <inheritdoc />
        public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.Yield();
            var currentRound = this.round++;
            IReadOnlyList<ToolCallingRequestedCall> requested = currentRound < calls ? [new ToolCallingRequestedCall($"call-{currentRound}", TOOL_ID, "{}", true)] : [];
            yield return ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(requested.Count is 0 ? "Here is the answer." : string.Empty, requested, []));
        }

        /// <inheritdoc />
        public void RecordAssistantTurn()
        {
        }

        /// <inheritdoc />
        public void RecordToolResult(string callId, string content, bool isError = false)
        {
            this.RecordedResults.Add(content);
            this.RecordedErrors.Add(isError);
        }

        public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools) => this.RecordToolResult(callId, content);
    }
}