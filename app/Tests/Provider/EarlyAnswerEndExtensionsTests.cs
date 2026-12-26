using AIStudio.Provider;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks what a place without a conversation says about an answer which ended early.
/// </summary>
/// <remarks>
/// What the user reads below an answer in a conversation is checked in EarlyAnswerEndNoticeTests.
/// </remarks>
[TestFixture]
public sealed class EarlyAnswerEndExtensionsTests
{
    [Test]
    public void EachReasonHasASentenceOfItsOwn()
    {
        var sentences = Enum.GetValues<EarlyAnswerEndReason>().Select(reason => reason.ResultFailure).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sentences, Is.Unique);
            Assert.That(sentences, Has.All.EndsWith("."));
        }
    }

    [Test]
    public void AResultGetsNoAdviceForAConversation([Values] EarlyAnswerEndReason reason)
    {
        // In the row of a file, there is nobody to ask for the rest, and no conversation to start anew:
        Assert.That(reason.ResultFailure, Does.Not.Contain("conversation").And.Not.Contain("Ask"));
    }
}