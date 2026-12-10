using AIStudio.Tools.ToolCallingSystem;

using MudBlazor;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the notices an answer shows about tool calls which needed the confirmation of the user.
/// </summary>
/// <remarks>
/// The notices tell why an answer lacks what a declined call would have found. One which says too little leaves
/// the user puzzled; one per call buries the answer under notices saying the same.
/// </remarks>
[TestFixture]
public sealed class ToolApprovalNoticeBuilderTests
{
    private const string WEB_SEARCH = "Web search";
    private const string READ_WEB_PAGE = "Read web page";

    [Test]
    public void ACallWhichRanAfterAConfirmationIsBlue()
    {
        var notice = ToolApprovalNoticeBuilder.Build([Call(1, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN)]).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notice.Severity, Is.EqualTo(Severity.Info));
            Assert.That(notice.Message, Does.Contain(WEB_SEARCH).And.Contain("to run"));
        }
    }

    [Test]
    public void AnAllowanceForTheChatSaysSo()
    {
        var notice = ToolApprovalNoticeBuilder.Build([
            Call(1, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN),
            Call(2, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT),
        ]).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notice.Severity, Is.EqualTo(Severity.Info));
            Assert.That(notice.Message, Does.Contain("for this chat"), "The user learns that the tool runs on without asking.");
        }
    }

    [Test]
    public void ADeclinedToolIsRed()
    {
        var notice = ToolApprovalNoticeBuilder.Build([Call(1, WEB_SEARCH, ToolInvocationTraceStatus.DECLINED, ToolApprovalDecision.DECLINE)]).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notice.Severity, Is.EqualTo(Severity.Error));
            Assert.That(notice.Message, Does.Contain("You declined"));
        }
    }

    [Test]
    public void ACallNobodyCouldConfirmSaysWhyItDidNotRun()
    {
        var notice = ToolApprovalNoticeBuilder.Build([Call(1, WEB_SEARCH, ToolInvocationTraceStatus.DECLINED, ToolApprovalDecision.NONE)]).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notice.Severity, Is.EqualTo(Severity.Error));
            Assert.That(notice.Message, Does.Contain("cannot be given here").And.Not.Contain("You declined"), "Nobody asked the user, so the notice must not blame them.");
        }
    }

    [Test]
    public void SomeCallsAllowedAndOthersDeclinedIsOrange()
    {
        var notice = ToolApprovalNoticeBuilder.Build([
            Call(1, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN),
            Call(2, WEB_SEARCH, ToolInvocationTraceStatus.DECLINED, ToolApprovalDecision.DECLINE),
        ]).Single();

        Assert.That(notice.Severity, Is.EqualTo(Severity.Warning));
    }

    [Test]
    public void EachToolGetsOneNoticeInTheOrderItWasFirstCalled()
    {
        var notices = ToolApprovalNoticeBuilder.Build([
            Call(3, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN),
            Call(2, READ_WEB_PAGE, ToolInvocationTraceStatus.DECLINED, ToolApprovalDecision.DECLINE),
            Call(1, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN),
            Call(4, WEB_SEARCH, ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.RUN),
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notices, Has.Count.EqualTo(2), "A model which searches three times gets one notice for the search, not three.");
            Assert.That(notices[0].Message, Does.Contain(WEB_SEARCH));
            Assert.That(notices[1].Message, Does.Contain(READ_WEB_PAGE));
        }
    }

    [Test]
    public void ACallWhichNeededNoConfirmationGetsNoNotice()
    {
        var notices = ToolApprovalNoticeBuilder.Build([
            Call(1, "Search the wiki", ToolInvocationTraceStatus.SUCCESS, ToolApprovalDecision.NONE),
            Call(2, "Search the data sources", ToolInvocationTraceStatus.ERROR, ToolApprovalDecision.NONE),
        ]);

        Assert.That(notices, Is.Empty, "Nobody had to confirm anything, so there is nothing to tell.");
    }

    private static ToolInvocationTrace Call(int order, string toolName, ToolInvocationTraceStatus status, ToolApprovalDecision approval) => new()
    {
        Order = order,
        ToolName = toolName,
        Status = status,
        Approval = approval,
    };
}