using AIStudio.AIOperations;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks which words of an answer a reason for refusing it quotes in the log: IDs and names, but no content.
/// </summary>
[TestFixture]
public sealed class ModelAnswerNamesTests
{
    [TestCase("C3", "C3")]
    [TestCase(" meeting.date ", "meeting.date")]
    [TestCase("IN_SLOT", "IN_SLOT")]
    [TestCase("aligned-columns", "aligned-columns")]
    [TestCase("in slot", "…")]
    [TestCase("30.11.2026", "…")]
    [TestCase("Ms. Example", "…")]
    [TestCase("Straße", "…")]
    [TestCase("日本", "…")]
    [TestCase("\"C3\"", "…")]
    [TestCase("", "…")]
    [TestCase(null, "…")]
    public void AReasonQuotesOnlyAnIDOrAName(string? text, string expected)
    {
        Assert.That(ModelAnswerNames.Quote(text), Is.EqualTo(expected));
    }

    [Test]
    public void AReasonQuotesNoLongWord()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ModelAnswerNames.Quote(new string('a', 40)), Is.EqualTo(new string('a', 40)));
            Assert.That(ModelAnswerNames.Quote(new string('a', 41)), Is.EqualTo("…"), "A long word is rather content than an ID.");
        }
    }
}