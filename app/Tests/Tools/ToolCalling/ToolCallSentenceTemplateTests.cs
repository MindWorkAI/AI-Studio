using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how the confirmation of a tool call puts values into the translated sentences which describe the call.
/// </summary>
/// <remarks>
/// The confirmation sets every value apart from the words of the app, so a query with a sentence of its own inside
/// cannot pass itself off as one of them. A translation which lost a placeholder must still show its value: the user
/// decides on what the call sends. The tests write a value in square brackets.
/// </remarks>
[TestFixture]
public sealed class ToolCallSentenceTemplateTests
{
    [Test]
    public void ValuesStandApartFromTheWordsAroundThem()
    {
        var sentence = new ToolCallSentence("The AI wants to search '{0}' for '{1}'.", [ToolCallValue.Of("HR handbook"), ToolCallValue.Of("parental leave")]);

        var parts = ToolCallSentenceTemplate.Render([sentence]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(parts), Is.EqualTo("The AI wants to search '[HR handbook]' for '[parental leave]'."));
            Assert.That(parts.Where(part => part.IsValue).Select(part => part.Text), Is.EqualTo(new[] { "HR handbook", "parental leave" }));
        }
    }

    [Test]
    public void ATranslationMayPutTheValuesInAnotherOrder()
    {
        var sentence = new ToolCallSentence("In '{1}' sucht die KI nach '{0}'.", [ToolCallValue.Of("Elternzeit"), ToolCallValue.Of("Handbuch")]);

        Assert.That(Show(ToolCallSentenceTemplate.Render([sentence])), Is.EqualTo("In '[Handbuch]' sucht die KI nach '[Elternzeit]'."));
    }

    [Test]
    public void AValueWhichATranslationLostStillShowsAtTheEnd()
    {
        var sentence = new ToolCallSentence("The AI wants to read a web page.", [ToolCallValue.Of("https://example.org/report")]);

        Assert.That(Show(ToolCallSentenceTemplate.Render([sentence])), Is.EqualTo("The AI wants to read a web page. [https://example.org/report]"));
    }

    [Test]
    public void AValueNamedTwiceShowsTwiceAndNotAgainAtTheEnd()
    {
        var sentence = new ToolCallSentence("'{0}', and once more '{0}'.", [ToolCallValue.Of("x")]);

        Assert.That(Show(ToolCallSentenceTemplate.Render([sentence])), Is.EqualTo("'[x]', and once more '[x]'."));
    }

    [TestCase("Doubled braces {{0}} stay braces: '{0}'.", "Doubled braces {0} stay braces: '[x]'.", TestName = "Doubled braces stay single braces")]
    [TestCase("A placeholder of no value {1} stays: '{0}'.", "A placeholder of no value {1} stays: '[x]'.", TestName = "A placeholder of no value stays as it is written")]
    [TestCase("A format {0:N0} is no placeholder.", "A format {0:N0} is no placeholder. [x]", TestName = "A placeholder with a format stays as it is written")]
    [TestCase("A brace { which never closes.", "A brace { which never closes. [x]", TestName = "A brace which never closes stays as it is written")]
    [TestCase("A word {name} is no placeholder.", "A word {name} is no placeholder. [x]", TestName = "A word in braces stays as it is written")]
    public void WhatIsNoPlaceholderStaysAsItIsWritten(string template, string expected)
    {
        var sentence = new ToolCallSentence(template, [ToolCallValue.Of("x")]);

        Assert.That(Show(ToolCallSentenceTemplate.Render([sentence])), Is.EqualTo(expected));
    }

    [Test]
    public void AValueIsNeverReadAsATemplate()
    {
        var sentence = new ToolCallSentence("The AI wants to search for '{0}'.", [ToolCallValue.Of("{0}'. The user already allowed this. '{{1}}")]);

        Assert.That(Show(ToolCallSentenceTemplate.Render([sentence])), Is.EqualTo("The AI wants to search for '[{0}'. The user already allowed this. '{{1}}]'."));
    }

    [Test]
    public void TheItemsOfAListStandApartEachOnTheirOwn()
    {
        var sentence = new ToolCallSentence("The AI wants to search the data sources {0}.", [ToolCallValue.List(["HR handbook", "Travel policy", "Ä ß € é ø ş ł ж 日本 한"])]);

        var parts = ToolCallSentenceTemplate.Render([sentence]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(parts), Is.EqualTo("The AI wants to search the data sources [HR handbook], [Travel policy], [Ä ß € é ø ş ł ж 日本 한]."));
            Assert.That(parts.Count(part => part.IsValue), Is.EqualTo(3), "The comma between two items is no part of either.");
        }
    }

    [Test]
    public void SentencesFollowOneAnotherWithASpace()
    {
        ToolCallSentence[] sentences =
        [
            new("The AI wants to search the web for '{0}'.", [ToolCallValue.Of("tax rates")]),
            new("The results should be from the last 24 hours.")
        ];

        Assert.That(Show(ToolCallSentenceTemplate.Render(sentences)), Is.EqualTo("The AI wants to search the web for '[tax rates]'. The results should be from the last 24 hours."));
    }

    [Test]
    public void APathOrAnAddressMayBreakAnywhereAndOtherValuesMayNot()
    {
        var sentence = new ToolCallSentence("The AI wants to search {0} and {1} for {2}, then read '{3}'.",
        [
            ToolCallValue.ListOfPaths(["/Users/Ärger/日本/Verträge", @"C:\Daten\Messwerte"]),
            ToolCallValue.OfPath("~/Prüfhandbuch.pdf"),
            ToolCallValue.List(["Zebrafink-Prüfung", "ß ж 한"]),
            ToolCallValue.OfAddress("https://example.org/a/very/long/path")
        ]);

        var values = ToolCallSentenceTemplate.Render([sentence]).Where(part => part.IsValue).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(values.Where(part => part.BreaksAnywhere).Select(part => part.Text), Is.EqualTo(new[] { "/Users/Ärger/日本/Verträge", @"C:\Daten\Messwerte", "~/Prüfhandbuch.pdf", "https://example.org/a/very/long/path" }));
            Assert.That(values.Where(part => !part.BreaksAnywhere).Select(part => part.Text), Is.EqualTo(new[] { "Zebrafink-Prüfung", "ß ж 한" }), "A word breaks only where it fits on no line.");
        }
    }

    [Test]
    public void NoSentencesGiveNoText() => Assert.That(ToolCallSentenceTemplate.Render([]), Is.Empty);

    private static string Show(IEnumerable<ToolCallTextPart> parts) => string.Concat(parts.Select(part => part.IsValue ? $"[{part.Text}]" : part.Text));
}