using AIStudio.Assistants.BeyondFactsLab;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks how the BeyondFacts Lab reads the answers of the requests of the window "Another reality".
/// </summary>
[TestFixture]
public sealed class BflStoryAnswerTests
{
    private const string LITERATURE = """
        ## [AUTHOR]
        Anna Beispiel

        ## [WORK]
        Nachtschichten, in: Beispielmagazin

        ## [URL]
        https://example.org/nachtschichten

        ## [STORY]
        Eine Tochter pflegt ihre Mutter
        und arbeitet nachts.

        ## [QUOTE]
        „Die Nacht gehört mir nicht mehr.“
        """;

    [Test]
    public void APerspectiveIsReadFromOneLine()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryAnswer.ReadPerspective("Pflegende Angehörige auf dem Land"), Is.EqualTo("Pflegende Angehörige auf dem Land"));
            Assert.That(BflStoryAnswer.ReadPerspective("„Pflegende Angehörige auf dem Land“."), Is.EqualTo("Pflegende Angehörige auf dem Land"));
            Assert.That(BflStoryAnswer.ReadPerspective("- **Pflegende Angehörige**\n"), Is.EqualTo("Pflegende Angehörige"));
            Assert.That(BflStoryAnswer.ReadPerspective("```\nPflegende Angehörige\n```"), Is.EqualTo("Pflegende Angehörige"));
            Assert.That(BflStoryAnswer.ReadPerspective("Eltern von Kindern mit „Förderbedarf“"), Is.EqualTo("Eltern von Kindern mit „Förderbedarf“"));
        }
    }

    [Test]
    public void APerspectiveWithAnExplanationOrTooLongIsNone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryAnswer.ReadPerspective("Pflegende Angehörige\n\nDiese Perspektive fehlt bisher."), Is.Empty);
            Assert.That(BflStoryAnswer.ReadPerspective(new string('a', BflStory.MAX_PERSPECTIVE_CHARACTERS + 1)), Is.Empty);
            Assert.That(BflStoryAnswer.ReadPerspective("  "), Is.Empty);
        }
    }

    [Test]
    public void ASceneIsReadWithoutACodeBlockAroundIt()
    {
        Assert.That(BflStoryAnswer.ReadScene("```markdown\nEine Szene.\n```"), Is.EqualTo("Eine Szene."));
    }

    [Test]
    public void ASceneWhichTheModelDeclinedIsNone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryAnswer.ReadScene("Keine Szene."), Is.Empty);
            Assert.That(BflStoryAnswer.ReadScene("„keine szene“"), Is.Empty);
            Assert.That(BflStoryAnswer.ReadScene("Keine Szene beschreibt das besser als diese."), Is.Not.Empty);
        }
    }

    [Test]
    public void ALongStoryEndsAtTheEndOfASentence()
    {
        var sentence = "Ein Satz, der von einem Tag erzählt. ";
        var text = string.Concat(Enumerable.Repeat(sentence, BflStory.MAX_TEXT_CHARACTERS / sentence.Length + 10));
        var limited = BflStoryAnswer.Limited(text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limited.Length, Is.LessThanOrEqualTo(BflStory.MAX_TEXT_CHARACTERS));
            Assert.That(limited, Does.EndWith("erzählt."));
        }
    }

    [Test]
    public void ALongStoryWithoutTheEndOfASentenceEndsWithAnEllipsis()
    {
        var limited = BflStoryAnswer.Limited(new string('a', BflStory.MAX_TEXT_CHARACTERS + 50));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limited.Length, Is.EqualTo(BflStory.MAX_TEXT_CHARACTERS));
            Assert.That(limited, Does.EndWith("a…"));
        }
    }

    [Test]
    public void TheTextTheSearchFoundIsReadFromItsSections()
    {
        var answer = BflStoryAnswer.ReadLiterature(LITERATURE);

        Assert.That(answer, Is.EqualTo(new BflLiteratureAnswer("Anna Beispiel", "Nachtschichten, in: Beispielmagazin", "https://example.org/nachtschichten", "Eine Tochter pflegt ihre Mutter\nund arbeitet nachts.", "Die Nacht gehört mir nicht mehr.")));
    }

    [Test]
    public void TheSearchMayQuoteNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("„Die Nacht gehört mir nicht mehr.“", "Kein Zitat.", StringComparison.Ordinal))?.Quote, Is.Empty);
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE[..LITERATURE.IndexOf("## [QUOTE]", StringComparison.Ordinal)])?.Quote, Is.Empty);
        }
    }

    [Test]
    public void TheAddressMayStandInALinkOrInAngleBrackets()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("https://example.org/nachtschichten", "[Nachtschichten](https://example.org/nachtschichten)", StringComparison.Ordinal))?.Url, Is.EqualTo("https://example.org/nachtschichten"));
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("https://example.org/nachtschichten", "<https://example.org/nachtschichten>", StringComparison.Ordinal))?.Url, Is.EqualTo("https://example.org/nachtschichten"));
        }
    }

    [Test]
    public void AnAnswerWithoutASourceOrWithAMissingPartIsNone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryAnswer.ReadLiterature("Keine Quelle"), Is.Null);
            Assert.That(BflStoryAnswer.ReadLiterature("„Keine Quelle.“"), Is.Null);
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("Anna Beispiel", string.Empty, StringComparison.Ordinal)), Is.Null);
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("## [WORK]", "## [TITLE]", StringComparison.Ordinal)), Is.Null);
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("https://example.org/nachtschichten", "example.org/nachtschichten", StringComparison.Ordinal)), Is.Null);
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE.Replace("https://example.org/nachtschichten", "ftp://example.org/nachtschichten", StringComparison.Ordinal)), Is.Null);
            Assert.That(BflStoryAnswer.ReadLiterature(LITERATURE + "\n\n## [AUTHOR]\nNoch jemand"), Is.Null);
        }
    }
}