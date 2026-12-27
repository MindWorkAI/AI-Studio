using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that an answer keeps why its provider ended it early, and that this stays with the user.
/// </summary>
[TestFixture]
public sealed class ContentTextEarlyEndTests
{
    private const string EXPLANATION = "This request was declined, ä ß 日本.";

    [Test]
    public void TheReasonArrivesWithTheStreamAndLeavesTheTextAlone()
    {
        var answer = new ContentText();
        answer.ApplyStreamChunk(new("The first half", []), "model-of-a-test", 2);
        var before = answer.EarlyEnd;
        answer.ApplyStreamChunk(new(string.Empty, []) { EarlyEnd = EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, "max_tokens") }, "model-of-a-test", 2);
        answer.ApplyStreamChunk(new(string.Empty, []), "model-of-a-test", 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Null);
            Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT), "A later chunk without a reason does not take it back.");
            Assert.That(answer.Text, Is.EqualTo("The first half"));
        }
    }

    [Test]
    public void AStoredAnswerKeepsTheReason()
    {
        var json = JsonSerializer.Serialize(Declined(), WorkspaceBehaviour.JSON_OPTIONS);

        var loaded = JsonSerializer.Deserialize<ContentText>(json, WorkspaceBehaviour.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.REFUSAL));
            Assert.That(loaded.EarlyEnd?.Explanation, Is.EqualTo(EXPLANATION));
            Assert.That(loaded.EarlyEnd?.LeftOutToolCalls, Is.True);
            Assert.That(json, Does.Contain("\"REFUSAL\""), "The name of the reason is stored, so that a new reason in between changes no stored chat.");
        }
    }

    [Test]
    public void AnAnswerStoredBeforeReasonsWereKeptStillLoads()
    {
        var content = JsonSerializer.Deserialize<ContentText>("""{ "text": "An answer from before." }""", WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(content.EarlyEnd, Is.Null);
    }

    [Test]
    public void ACopiedAnswerKeepsTheReason()
    {
        var original = Declined();

        var copy = (ContentText)original.DeepClone();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(copy.EarlyEnd, Is.EqualTo(original.EarlyEnd));
            Assert.That(copy.EarlyEnd, Is.Not.SameAs(original.EarlyEnd));
        }
    }

    [Test]
    public async Task NoLaterMessageTellsTheModelAboutTheReason()
    {
        var answer = Declined();
        answer.Text = "I will look that up.";
        var block = new ContentBlock { Role = ChatRole.AI, ContentType = ContentType.TEXT, Content = answer };

        var textForModel = ToolCallHistoryNote.TextForModel(block, await answer.PrepareTextContentForAI(null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(textForModel, Does.Contain("I will look that up."));
            Assert.That(textForModel, Does.Not.Contain(EXPLANATION), "Somebody else wrote it, and no filter for prompt injections saw it.");
        }
    }

    [Test]
    public void OnlyAnAnswerWithoutTextAndReasonIsEmpty()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new ContentText { Text = " \n" }.IsEmptyAnswer, Is.True);
            Assert.That(new ContentText { Text = "Berlin." }.IsEmptyAnswer, Is.False);
            Assert.That(Declined().IsEmptyAnswer, Is.False, "The user has to read why there is no answer.");
        }
    }

    [Test]
    public void WhatAProviderWritesStaysShort()
    {
        var earlyEnd = EarlyAnswerEnd.Of(EarlyAnswerEndReason.OTHER, new('x', 5_000), $"  {new string('y', 5_000)}  ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(earlyEnd.ProviderReason, Has.Length.LessThan(200));
            Assert.That(earlyEnd.Explanation, Has.Length.LessThan(600).And.StartsWith("y"));
        }
    }

    private static ContentText Declined() => new() { EarlyEnd = EarlyAnswerEnd.Of(EarlyAnswerEndReason.REFUSAL, "refusal", EXPLANATION) with { LeftOutToolCalls = true } };
}