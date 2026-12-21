using AIStudio.Tools.DocumentSegments;

namespace AIStudio.Tests.Tools.DocumentSegments;

/// <summary>
/// Checks how the text of a segment carries its tags to a model and back.
/// </summary>
[TestFixture]
public sealed class TaggedTextTests
{
    [TestCase("𞤀𞤣𞤤𞤢𞤥", ExpectedResult = true)]
    [TestCase("𠮷野家", ExpectedResult = true)]
    [TestCase("ä ß ж 日本 한", ExpectedResult = true)]
    [TestCase("a\u0308", ExpectedResult = true)]
    [TestCase("42 € 😀", ExpectedResult = false)]
    public bool LettersBeyondTheBasicPlaneAreLetters(string words) => new TaggedTextBuilder().Words(words).Build().HasLetters;

    [Test]
    public void TheBuilderNumbersTheTagsAndMergesTheWords()
    {
        var builder = new TaggedTextBuilder().Words("Read ").Words("the ");
        var link = builder.Open();
        builder.Words("manual");
        builder.Close(link);
        var footnote = builder.Placeholder();
        var text = builder.Words(" first.").Build();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(link, Is.EqualTo(1));
            Assert.That(footnote, Is.EqualTo(2));
            Assert.That(text.ToString(), Is.EqualTo("Read the <1>manual</1><2/> first."));
            Assert.That(text.PlainText, Is.EqualTo("Read the manual first."));
            Assert.That(text.HasTags, Is.True);
        }
    }

    [Test]
    public void AWrittenTextIsReadAsItWasBuilt()
    {
        const string TEXT = "Lies <1>das <2>Handbuch</2></1> zuerst.<3/>";

        Assert.That(TaggedText.TryRead(TEXT, out var text, out var issue), Is.True, issue);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text!.ToString(), Is.EqualTo(TEXT));
            Assert.That(text.Tokens.Count(token => token.Kind is TaggedTokenKind.OPEN), Is.EqualTo(2));
            Assert.That(text.Tokens.Count(token => token.Kind is TaggedTokenKind.PLACEHOLDER), Is.EqualTo(1));
        }
    }

    [TestCase("x < y and y > z")]
    [TestCase("<b>bold</b>")]
    [TestCase("<01>")]
    [TestCase("< 1 >")]
    [TestCase("</1/>")]
    [TestCase("</ 1>")]
    [TestCase("<1 / >")]
    [TestCase("<1234567>")]
    public void WhatOnlyLooksLikeATagStaysWords(string value)
    {
        Assert.That(TaggedText.TryRead(value, out var text, out var issue), Is.True, issue);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text!.HasTags, Is.False);
            Assert.That(text.PlainText, Is.EqualTo(value));
            Assert.That(TaggedText.ContainsTagLikeText(value), Is.False);
        }
    }

    [Test]
    public void SpacesBeforeTheEndOfATagAreRead()
    {
        var text = Read("Lies <1 >das Handbuch</1 > zuerst.<2  />");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.ToString(), Is.EqualTo("Lies <1>das Handbuch</1> zuerst.<2/>"), "Models used to XML write tags so.");
            Assert.That(TaggedText.ContainsTagLikeText("Press <1 /> to continue."), Is.True);
            Assert.That(TaggedText.RemoveTags("<1 >Ein</1 > Link<2 />"), Is.EqualTo("Ein Link"));
        }
    }

    [TestCase("<1>open", "never closed")]
    [TestCase("closed</1>", "no opening tag")]
    [TestCase("<1><2>overlapping</1></2>", "must not overlap")]
    [TestCase("<1>twice</1><1>twice</1>", "more than one tag")]
    [TestCase("<1/> and <1/>", "more than one tag")]
    public void TagsWhichDoNotFitTogetherAreNamed(string value, string expectedIssue)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TaggedText.TryRead(value, out var text, out var issue), Is.False);
            Assert.That(text, Is.Null);
            Assert.That(issue, Does.Contain(expectedIssue));
        }
    }

    [Test]
    public void TagsOfTheirOwnMayMoveAndPairsMayMoveWithTheirWords()
    {
        var source = Read("Click <1>here</1> to open the <2>settings</2>.<3/>");
        var translation = Read("<3/>Öffnen Sie die <2>Einstellungen</2>, indem Sie <1>hier</1> klicken.");

        Assert.That(translation.HasSameTagsAs(source, out var issue), Is.True, issue);
    }

    [Test]
    public void AMissingAndAnAddedTagAreNamed()
    {
        var source = Read("Click <1>here</1>.<2/>");
        var translation = Read("Klicken Sie hier.<3/>");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(translation.HasSameTagsAs(source, out var issue), Is.False);
            Assert.That(issue, Does.Contain("<1>…</1> is missing"));
            Assert.That(issue, Does.Contain("<2/> is missing"));
            Assert.That(issue, Does.Contain("<3/> does not belong"));
        }
    }

    [Test]
    public void APairWhichLeavesItsPairIsNamed()
    {
        var source = Read("<1>See <2>the manual</2></1>.");
        var translation = Read("<1>Siehe</1> <2>das Handbuch</2>.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(translation.HasSameTagsAs(source, out var issue), Is.False);
            Assert.That(issue, Does.Contain("<2>…</2> must stay inside the pair <1>…</1>"));
        }
    }

    [Test]
    public void APairTurnedIntoATagOfItsOwnIsNamed()
    {
        var source = Read("A <1>link</1>.");
        var translation = Read("Ein Link<1/>.");

        Assert.That(translation.HasSameTagsAs(source, out _), Is.False);
    }

    [TestCase("Sehr<1> fette </1>Wörter", "Sehr <1>fette</1> Wörter")]
    [TestCase("<1><2> fett</2> und kursiv </1>.", " <1><2>fett</2> und kursiv</1> .")]
    [TestCase("<1>  </1>", "  <1></1>")]
    [TestCase("Ohne<1/> Paar ", "Ohne<1/> Paar ")]
    public void WhiteSpaceAtTheInnerEdgesOfAPairGoesOutsideOfIt(string value, string expected)
    {
        Assert.That(Read(value).WithWhiteSpaceOutsideOfPairs().ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void RemovingTheTagsLeavesTheWords()
    {
        Assert.That(TaggedText.RemoveTags("<1>Ein</1> Link<2/> und </3>x < y"), Is.EqualTo("Ein Link und x < y"));
    }

    [Test]
    public void WordsWhichReadAsATagAreFound()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TaggedText.ContainsTagLikeText("Press <1> to continue."), Is.True);
            Assert.That(TaggedText.ContainsTagLikeText("Use <br/> for a break."), Is.False);
        }
    }

    [Test]
    public void WordsWhichReadAsATagOnlyTogetherAreFound()
    {
        var builder = new TaggedTextBuilder().Words("Press <1");
        var merged = builder.Words("> to continue.").Build();

        var apart = new TaggedTextBuilder().Words("Press <1");
        apart.Placeholder();
        apart.Words("> to continue.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(merged.HasTagLikeWords, Is.True, "Words from two parts of the source meet in the segment.");
            Assert.That(apart.Build().HasTagLikeWords, Is.False, "A tag between the words keeps them apart.");
        }
    }

    [Test]
    public void LettersAreWhatAModelWorksOn()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read("2026 – 42 %<1/>").HasLetters, Is.False, "Numbers and signs stay as they are.");
            Assert.That(Read("<1>日本語</1>").HasLetters, Is.True, "Letters of any script count.");
        }
    }

    private static TaggedText Read(string value)
    {
        Assert.That(TaggedText.TryRead(value, out var text, out var issue), Is.True, issue);
        return text!;
    }
}