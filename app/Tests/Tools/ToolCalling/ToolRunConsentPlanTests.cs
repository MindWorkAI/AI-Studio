using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what work in the background asks about once before it starts, and what cannot run there at all.
/// </summary>
/// <remarks>
/// A collection which the plan leaves out although it needs confirmation would make every call of it fail
/// with nobody to confirm, and the user would not learn why. A collection which the plan asks about although
/// an allowance beforehand does not count for it would let the user allow something which then never runs.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolRunConsentPlanTests : ToolRegistryTestBase
{
    private const string WEB_COLLECTION = "web";

    [Test]
    public void AToolWhichRequiresConfirmationIsAskedAbout()
    {
        var plan = Plan(Policy(), [Tool("search", ToolOutboundData.THIRD_PARTY_QUERIES)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.EquivalentTo(new[] { "search" }));
            Assert.That(plan.CollectionsWhichCannotRun, Is.Empty);
        }
    }

    [TestCase(ToolOutboundData.NONE)]
    [TestCase(ToolOutboundData.CONFIGURED_SERVICE)]
    public void AToolWhichKeepsItsDataInsideIsNotAskedAbout(ToolOutboundData outboundData)
    {
        var plan = Plan(Policy(), [Tool("wiki", outboundData)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.Empty);
            Assert.That(plan.CollectionsWhichCannotRun, Is.Empty);
        }
    }

    [Test]
    public void WhatTheUserDecidedForACollectionCountsOverItsDefault()
    {
        var tools = new[]
        {
            Tool("web_search", ToolOutboundData.THIRD_PARTY_QUERIES),
            Tool("web_read_page", ToolOutboundData.MODEL_CHOSEN_ADDRESSES),
            Tool("mailboxes", ToolOutboundData.CONFIGURED_SERVICE),
        };

        var needs = new Dictionary<string, ToolApprovalNeed>(StringComparer.Ordinal)
        {
            [WEB_COLLECTION] = ToolApprovalNeed.NOT_REQUIRED,
            ["mailboxes"] = ToolApprovalNeed.REQUIRED,
        };

        var plan = Plan(Policy(needs: needs), tools);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.EquivalentTo(new[] { "mailboxes" }), "The web needs no confirmation for this user, the mailboxes do.");
            Assert.That(plan.CollectionsWhichCannotRun, Is.Empty);
        }
    }

    [Test]
    public void NothingIsAskedAboutWhenTheUserNeverWantsToBeAsked()
    {
        var plan = Plan(Policy(ToolApprovalMode.NEVER_ASK), [Tool("search", ToolOutboundData.THIRD_PARTY_QUERIES)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.Empty);
            Assert.That(plan.CollectionsWhichCannotRun, Is.Empty);
        }
    }

    [Test]
    public void EveryToolIsAskedAboutWhenTheUserWantsToBeAskedForEveryTool()
    {
        var plan = Plan(Policy(ToolApprovalMode.ASK_FOR_EVERY_TOOL), [Tool("wiki", ToolOutboundData.NONE)]);
        Assert.That(plan.CollectionsToAsk, Is.EquivalentTo(new[] { "wiki" }));
    }

    [Test]
    public void AToolWhichAlwaysAsksIsAskedAboutAlsoWhenTheUserNeverWantsToBeAsked()
    {
        var plan = Plan(Policy(ToolApprovalMode.NEVER_ASK), [Tool("files", ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.EquivalentTo(new[] { "files" }), "The tool insists on being asked, whatever the user chose.");
            Assert.That(plan.CollectionsWhichCannotRun, Is.Empty);
        }
    }

    [Test]
    public void AToolWhichAsksForEveryCallCannotRunInTheBackground()
    {
        var plan = Plan(Policy(), [Tool("delete", ToolOutboundData.NONE, ToolApprovalRequirement.EVERY_CALL)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.Empty, "An allowance beforehand never counts for it, so asking would mislead the user.");
            Assert.That(plan.CollectionsWhichCannotRun, Is.EquivalentTo(new[] { "delete" }));
        }
    }

    [Test]
    public void NothingWhichNeedsConfirmationCanRunWhenTheOrganizationForbidsAllowancesBeforehand()
    {
        var tools = new[]
        {
            Tool("search", ToolOutboundData.THIRD_PARTY_QUERIES),
            Tool("files", ToolOutboundData.NONE, ToolApprovalRequirement.ALWAYS),
            Tool("wiki", ToolOutboundData.CONFIGURED_SERVICE),
        };

        var plan = Plan(Policy(mayApproveForWholeChat: false), tools);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.Empty);
            Assert.That(plan.CollectionsWhichCannotRun, Is.EquivalentTo(new[] { "search", "files" }), "The wiki needs no confirmation, so it runs.");
        }
    }

    [Test]
    public void ACollectionDecidedBeforeIsLeftOut()
    {
        var tools = new[]
        {
            Tool("search", ToolOutboundData.THIRD_PARTY_QUERIES),
            Tool("delete", ToolOutboundData.NONE, ToolApprovalRequirement.EVERY_CALL),
        };

        var plan = Plan(Policy(), tools, new HashSet<string>(StringComparer.Ordinal) { "search", "delete" });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.Empty, "The user decided about it before.");
            Assert.That(plan.CollectionsWhichCannotRun, Is.Empty, "The user learned about it before.");
        }
    }

    [Test]
    public void TwoToolsOfOneCollectionAreAskedAboutOnce()
    {
        var tools = new[]
        {
            Tool("web_search", ToolOutboundData.THIRD_PARTY_QUERIES),
            Tool("web_read_page", ToolOutboundData.MODEL_CHOSEN_ADDRESSES),
        };

        var plan = Plan(Policy(), tools);
        Assert.That(plan.CollectionsToAsk, Is.EquivalentTo(new[] { WEB_COLLECTION }));
    }

    [Test]
    public void ACollectionWithToolsOfBothKindsIsAskedAboutAndReported()
    {
        var tools = new[]
        {
            Tool("web_search", ToolOutboundData.THIRD_PARTY_QUERIES),
            Tool("web_publish", ToolOutboundData.THIRD_PARTY_QUERIES, ToolApprovalRequirement.EVERY_CALL),
        };

        var plan = Plan(Policy(), tools);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.CollectionsToAsk, Is.EquivalentTo(new[] { WEB_COLLECTION }), "The allowance counts for the search.");
            Assert.That(plan.CollectionsWhichCannotRun, Is.EquivalentTo(new[] { WEB_COLLECTION }), "It does not count for publishing.");
        }
    }

    private static TestTool Tool(string toolId, ToolOutboundData outboundData, ToolApprovalRequirement requirement = ToolApprovalRequirement.BY_MODE) => new(Definition(toolId))
    {
        OutboundData = outboundData,
        ApprovalRequirement = requirement,
    };

    // The tools whose IDs start with "web_" form one collection; every other tool forms one of its own:
    private static ToolApprovalPolicy Policy(ToolApprovalMode mode = ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL, bool mayApproveForWholeChat = true, IReadOnlyDictionary<string, ToolApprovalNeed>? needs = null) =>
        new(mode, mayApproveForWholeChat, toolId => toolId.StartsWith("web_", StringComparison.Ordinal) ? WEB_COLLECTION : toolId)
        {
            NeedByCollectionId = needs ?? ToolApprovalPolicy.DEFAULT.NeedByCollectionId,
        };

    private static ToolRunConsentPlan Plan(ToolApprovalPolicy policy, IEnumerable<TestTool> tools, IReadOnlySet<string>? alreadyDecided = null) =>
        ToolRunConsentPlan.Of(policy, tools.ToDictionary(tool => tool.GetDefinition().Id, IToolImplementation (tool) => tool, StringComparer.Ordinal), alreadyDecided);
}