using AIStudio.Assistants.BeyondFactsLab;
using AIStudio.Chat;
using AIStudio.Provider;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks that the BeyondFacts Lab stores no answer which its provider ended early.
/// </summary>
[TestFixture]
public sealed class BflHiddenRequestTests
{
    [Test]
    public void AnAnswerWhichEndedEarlyFailsWithItsReason([Values] EarlyAnswerEndReason reason, [Values("", "## Half a result")] string text)
    {
        var answer = new ContentText { Text = text, EarlyEnd = EarlyAnswerEnd.Of(reason, "synthetic_reason", "The words of the provider.") };
        var exception = Assert.Throws<ProviderRequestException>(() => BflHiddenRequest.ThrowIfEndedEarly(answer, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception.FailureReason, Is.EqualTo(ProviderRequestFailureReason.ANSWER_ENDED_EARLY));
            Assert.That(exception.UserMessage, Does.StartWith(reason.ResultFailure));
            Assert.That(exception.UserMessage, Does.Not.Contain("The words of the provider."), "The message goes into the log, and the explanation may quote the conversation.");
        }
    }

    [Test]
    public void ACompleteAnswerPasses() => Assert.DoesNotThrow(() => BflHiddenRequest.ThrowIfEndedEarly(new ContentText { Text = "## A result" }, CancellationToken.None));

    [Test]
    public void AStopByThePersonComesFirst()
    {
        var answer = new ContentText { EarlyEnd = EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, "synthetic_reason") };

        Assert.DoesNotThrow(() => BflHiddenRequest.ThrowIfEndedEarly(answer, new CancellationToken(canceled: true)));
    }
}