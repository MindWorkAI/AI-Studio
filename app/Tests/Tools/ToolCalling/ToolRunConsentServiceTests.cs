using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the user hears when tools cannot run in the background.
/// </summary>
/// <remarks>
/// A user who switched off allowances beforehand themselves would look for a rule of their organization which
/// does not exist, so the message names the organization only when it locked that option.
/// </remarks>
[TestFixture]
public sealed class ToolRunConsentServiceTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void AnOptionTheUserSwitchedOffPointsToTheirSettings(bool mayRunWithoutTools)
    {
        var message = ToolRunConsentService.GetMessageForToolsWhichCannotRun(false, false, mayRunWithoutTools);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.StartWith("Your settings require you"));
            Assert.That(message, Does.Contain("tool settings"));
            Assert.That(message, Does.Not.Contain("organization"));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AnOptionTheOrganizationLockedNamesTheOrganization(bool mayRunWithoutTools)
    {
        var message = ToolRunConsentService.GetMessageForToolsWhichCannotRun(false, true, mayRunWithoutTools);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.StartWith("Your organization requires you"));
            Assert.That(message, Does.Not.Contain("tool settings"));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AToolWhichAsksForEveryCallNamesNobody(bool isAllowanceLockedByOrganization)
    {
        var message = ToolRunConsentService.GetMessageForToolsWhichCannotRun(true, isAllowanceLockedByOrganization, true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.StartWith("These tools ask you"));
            Assert.That(message, Does.Not.Contain("organization"));
            Assert.That(message, Does.Not.Contain("settings"));
        }
    }

    [TestCase(true, true)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void TheMessageSaysWhatTheAssistantDoesWithoutItsTools(bool mayApproveForWholeChat, bool isAllowanceLockedByOrganization)
    {
        var withoutTools = ToolRunConsentService.GetMessageForToolsWhichCannotRun(mayApproveForWholeChat, isAllowanceLockedByOrganization, true);
        var notAtAll = ToolRunConsentService.GetMessageForToolsWhichCannotRun(mayApproveForWholeChat, isAllowanceLockedByOrganization, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutTools, Does.Contain("so it runs without these tools"));
            Assert.That(notAtAll, Does.Contain("so it cannot start"));
            Assert.That(withoutTools, Does.Contain("{0}"));
            Assert.That(notAtAll, Does.Contain("{0}"));
        }
    }
}