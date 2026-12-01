using AIStudio.Components;
using AIStudio.Tools.AIJobs;
using AIStudio.Tools.Media;

using MudBlazor;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the icon of a chat in the workspace list shows for the states of its transcript and its
/// answer, and for an answer whose outcome the user has not seen yet.
/// </summary>
/// <remarks>
/// A state without an entry in the tables of <see cref="ChatIndicator"/> falls back to the plain chat
/// icon, and nobody would notice that the work going on in a chat no longer shows.
/// </remarks>
[TestFixture]
public sealed class ChatIndicatorTests
{
    [Test]
    public void EveryTranscriptStateHasAnEntry()
    {
        var missing = Enum.GetValues<MediaImportStatus>().Where(state => !ChatIndicator.TRANSCRIPT_STATES.ContainsKey(state));
        Assert.That(missing, Is.Empty, "Add an entry to ChatIndicator.TRANSCRIPT_STATES for every new state of a transcript.");
    }

    [Test]
    public void EveryAnswerStateHasAnEntry()
    {
        var missing = Enum.GetValues<AIJobStatus>().Where(state => !ChatIndicator.ANSWER_STATES.ContainsKey(state));
        Assert.That(missing, Is.Empty, "Add an entry to ChatIndicator.ANSWER_STATES for every new state of an answer.");
    }

    [Test]
    public void EveryUnseenAnswerStateHasAnEntry()
    {
        var missing = Enum.GetValues<AIJobStatus>().Where(state => !ChatIndicator.UNSEEN_ANSWER_STATES.ContainsKey(state));
        Assert.That(missing, Is.Empty, "Add an entry to ChatIndicator.UNSEEN_ANSWER_STATES for every new state of an answer.");
    }

    [Test]
    public void AnAnswerShowsOneIconInAllOfItsSteps([Values] bool isAnswerOutcomeSeen)
    {
        var indicators = new[] { AIJobStatus.QUEUED, AIJobStatus.WAITING_FOR_REMOTE, AIJobStatus.RUNNING }
            .Select(state => ChatIndicator.Of(transcriptState: null, state, isAnswerOutcomeSeen))
            .Distinct()
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(indicators, Has.Count.EqualTo(1));
            Assert.That(indicators[0].IsSpinning, Is.True);
        }
    }

    [Test]
    public void AnAnswerWrittenInTheBackgroundShowsAsUnread()
    {
        var indicator = ChatIndicator.Of(transcriptState: null, AIJobStatus.COMPLETED, isAnswerOutcomeSeen: false);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.ANSWER_UNREAD));
    }

    [Test]
    public void AnAnswerFailedInTheBackgroundShowsTheFailure()
    {
        var indicator = ChatIndicator.Of(transcriptState: null, AIJobStatus.FAILED, isAnswerOutcomeSeen: false);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.ANSWER_FAILED));
    }

    [Test]
    public void AnAnswerCanceledInTheBackgroundShowsThePlainIcon()
    {
        var indicator = ChatIndicator.Of(transcriptState: null, AIJobStatus.CANCELED, isAnswerOutcomeSeen: false);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.PLAIN));
    }

    [TestCase(AIJobStatus.COMPLETED)]
    [TestCase(AIJobStatus.CANCELED)]
    [TestCase(AIJobStatus.FAILED)]
    public void AnAnswerSeenOnceShowsThePlainIcon(AIJobStatus answerState)
    {
        var indicator = ChatIndicator.Of(transcriptState: null, answerState, isAnswerOutcomeSeen: true);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.PLAIN));
    }

    [Test]
    public void AnUnseenAnswerComesBeforeHowTheLastTranscriptEnded()
    {
        var indicator = ChatIndicator.Of(MediaImportStatus.SUCCEEDED, AIJobStatus.FAILED, isAnswerOutcomeSeen: false);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.ANSWER_FAILED));
    }

    [Test]
    public void ATranscriptBeingMadeComesBeforeAnUnseenAnswer()
    {
        var indicator = ChatIndicator.Of(MediaImportStatus.RUNNING, AIJobStatus.COMPLETED, isAnswerOutcomeSeen: false);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.TRANSCRIPT_STATES[MediaImportStatus.RUNNING]));
    }

    [Test]
    public void AnAnswerBeingWrittenComesBeforeHowTheLastTranscriptEnded()
    {
        var indicator = ChatIndicator.Of(MediaImportStatus.SUCCEEDED, AIJobStatus.RUNNING);
        Assert.That(indicator.IsSpinning, Is.True);
    }

    [Test]
    public void HowATranscriptEndedStaysOnceTheAnswerIsDone()
    {
        var indicator = ChatIndicator.Of(MediaImportStatus.FAILED, AIJobStatus.COMPLETED);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.TRANSCRIPT_STATES[MediaImportStatus.FAILED]));
    }

    [TestCase(MediaImportStatus.SUCCEEDED)]
    [TestCase(MediaImportStatus.WARNING)]
    public void ATranscriptMadeInTheBackgroundShowsAsUnread(MediaImportStatus transcriptState)
    {
        var indicator = ChatIndicator.Of(transcriptState, answerState: null);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.ANSWER_UNREAD), "A transcript shows what an answer shows, also one with warnings.");
    }

    [Test]
    public void ATranscriptFailedInTheBackgroundShowsTheFailure()
    {
        var indicator = ChatIndicator.Of(MediaImportStatus.FAILED, answerState: null);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.ANSWER_FAILED));
    }

    [Test]
    public void ATranscriptCanceledByTheUserShowsThePlainIcon()
    {
        var indicator = ChatIndicator.Of(MediaImportStatus.CANCELLED, answerState: null);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.PLAIN));
    }

    [Test]
    public void AnUnreadAnswerIsBlue()
    {
        Assert.That(ChatIndicator.ANSWER_UNREAD.Color, Is.EqualTo(Color.Info), "Blue means new in the list; purple is the open chat's.");
    }

    [Test]
    public void WorkGoingOnSpinsInTheGrayOfItsRow([Values] bool isTranscript)
    {
        var indicator = isTranscript
            ? ChatIndicator.Of(MediaImportStatus.RUNNING, answerState: null)
            : ChatIndicator.Of(transcriptState: null, AIJobStatus.RUNNING);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(indicator.IsSpinning, Is.True);
            Assert.That(indicator.Color, Is.EqualTo(Color.Inherit), "A spinner takes no color of its own, so blue keeps meaning new.");
        }
    }

    [Test]
    public void AChatWithoutAnyWorkShowsThePlainIcon()
    {
        var indicator = ChatIndicator.Of(transcriptState: null, answerState: null);
        Assert.That(indicator, Is.EqualTo(ChatIndicator.PLAIN));
    }
}