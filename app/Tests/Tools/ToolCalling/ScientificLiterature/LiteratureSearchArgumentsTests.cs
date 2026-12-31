using System.Text;
using System.Text.Json.Nodes;

using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks how the arguments of a search for scientific literature are read.
/// </summary>
/// <remarks>
/// Models know the query languages of many databases and use them unasked. A database would look for such signs as words and
/// find nothing, which reads as if there were no literature. So the tool says what is wrong instead of guessing.
/// </remarks>
[TestFixture]
public sealed class LiteratureSearchArgumentsTests
{
    [Test]
    public void WordsAndPhrasesBecomeTerms()
    {
        Assert.That(TermsOf("\"active retrieval\"  augmented   generation"), Is.EqualTo(new[] { "active retrieval", "augmented", "generation" }));
    }

    [TestCase("“active retrieval” generation")]
    [TestCase("„active retrieval“ generation")]
    [TestCase("«active  retrieval» generation")]
    public void TypographicQuotationMarksEnclosePhrasesAsWell(string query)
    {
        Assert.That(TermsOf(query), Is.EqualTo(new[] { "active retrieval", "generation" }));
    }

    [TestCase("C++ compilers", "C++", "compilers")]
    [TestCase("A* search", "A*", "search")]
    [TestCase("SU(2) gauge theory", "SU(2)", "gauge", "theory")]
    [TestCase("Attention: a survey", "Attention:", "a", "survey")]
    [TestCase("one for all: a survey", "one", "for", "all:", "a", "survey")]
    [TestCase("science and society", "science", "and", "society")]
    [TestCase("\"War AND Peace\"", "War AND Peace")]
    [TestCase("temperature -40 degrees", "temperature", "-40", "degrees")]
    public void SignsWithinATextStay(string query, params string[] expected)
    {
        Assert.That(TermsOf(query), Is.EqualTo(expected));
    }

    [Test]
    public void ALoneSignIsNoTerm()
    {
        Assert.That(TermsOf("attention – a survey & more"), Is.EqualTo(new[] { "attention", "a", "survey", "more" }));
    }

    [TestCase("Schrödinger Gleichung", "Schrödinger", "Gleichung")]
    [TestCase("уравнение Шрёдингера", "уравнение", "Шрёдингера")]
    [TestCase("量子 力学", "量子", "力学")]
    [TestCase("σχετικότητα", "σχετικότητα")]
    public void TermsOfEveryScriptStay(string query, params string[] expected)
    {
        Assert.That(TermsOf(query), Is.EqualTo(expected));
    }

    [Test]
    public void ALetterOfTwoCodePointsBecomesOne()
    {
        var query = Read("Schrödinger".Normalize(NormalizationForm.FormD), author: "Jürgen Müller".Normalize(NormalizationForm.FormD));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(query.Terms, Is.EqualTo(new[] { "Schrödinger" }), "A database may know only the letter with one code point.");
            Assert.That(query.Author, Is.EqualTo("Jürgen Müller"));
        }
    }

    [TestCase("au:Einstein relativity", "'au:'")]
    [TestCase("au:\"Albert Einstein\"", "'au:'")]
    [TestCase("TI:attention", "'TI:'")]
    [TestCase("submittedDate:[2023 TO 2024]", "'submittedDate:'")]
    [TestCase("retrieval AND generation", "'AND'")]
    [TestCase("retrieval OR search", "'OR'")]
    [TestCase("transform*", "'transform*'")]
    [TestCase("jaguar -car", "'-car'")]
    public void AQueryLanguageIsRefusedWithAHint(string query, string named)
    {
        var refusal = Assert.Throws<ArgumentException>(() => Read(query));

        Assert.That(refusal!.Message, Does.StartWith("Argument 'query'").And.Contain(named));
    }

    [TestCase("\"active retrieval", "odd number of quotation marks")]
    [TestCase("\"\"", "at least one word")]
    [TestCase("- & –", "at least one word")]
    public void AQueryWithoutUsableWordsIsRefused(string query, string reason)
    {
        var refusal = Assert.Throws<ArgumentException>(() => Read(query));

        Assert.That(refusal!.Message, Does.Contain(reason));
    }

    [Test]
    public void ALongQueryIsRefused()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Assert.Throws<ArgumentException>(() => Read(string.Join(' ', Enumerable.Repeat("word", 21))))!.Message, Does.Contain("at most 20 words and phrases, but had 21"));
            Assert.That(Assert.Throws<ArgumentException>(() => Read(new string('a', 301)))!.Message, Does.Contain("at most 300 characters"));
        }
    }

    [TestCase("Jürgen Schmidhuber", "Jürgen Schmidhuber")]
    [TestCase("Schmidhuber, Jürgen", "Jürgen Schmidhuber")]
    [TestCase("Müjde And", "Müjde And")]
    [TestCase("O'Brien", "O'Brien")]
    [TestCase("山中伸弥", "山中伸弥")]
    public void AnAuthorHasTheGivenNameFirst(string author, string expected)
    {
        Assert.That(Read("networks", author: author).Author, Is.EqualTo(expected));
    }

    [TestCase("Ashish Vaswani et al.")]
    [TestCase("Vaswani and Shazeer")]
    [TestCase("Vaswani; Shazeer")]
    [TestCase("Vaswani, Shazeer, Parmar")]
    [TestCase("Vaswani,")]
    [TestCase("au:Vaswani")]
    [TestCase("\"Ashish Vaswani\"")]
    public void SeveralAuthorsOrAnotherNotationAreRefused(string author)
    {
        Assert.That(Assert.Throws<ArgumentException>(() => Read("attention", author: author))!.Message, Does.StartWith("Argument 'author' must be the name of one author"));
    }

    [Test]
    public void TheYearsLimitThePeriod()
    {
        var query = Read("attention", fromYear: 2017, toYear: 2019);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(query.FromYear, Is.EqualTo(2017));
            Assert.That(query.ToYear, Is.EqualTo(2019));
            Assert.That(Assert.Throws<ArgumentException>(() => Read("attention", fromYear: 2020, toYear: 2019))!.Message, Does.Contain("must not be later than 'to_year', but was 2020 instead of 2019"));
            Assert.That(Assert.Throws<ArgumentException>(() => Read("attention", fromYear: 23))!.Message, Does.Contain("must be a year such as 2023, but was 23."));
        }
    }

    [Test]
    public void WithoutOptionalArgumentsNothingIsRestricted()
    {
        var query = Read("attention");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(query.Author, Is.Null);
            Assert.That(query.FromYear, Is.Null);
            Assert.That(query.ToYear, Is.Null);
            Assert.That(query.Page, Is.EqualTo(1));
            Assert.That(query.PageSize, Is.EqualTo(7));
            Assert.That(query.Sort, Is.EqualTo(PublicationSort.RELEVANCE));
            Assert.That(Read("attention", sort: "newest").Sort, Is.EqualTo(PublicationSort.NEWEST));
        }
    }

    [Test]
    public void TheSortAndThePageHaveToBeKnown()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Assert.Throws<ArgumentException>(() => Read("attention", sort: "citations"))!.Message, Does.Contain("one of relevance, newest"));
            Assert.That(Assert.Throws<ArgumentException>(() => LiteratureSearchArguments.Read(Arguments("""{"query":"attention"}"""), 7))!.Message, Does.Contain("Missing required argument 'sort'"));
            Assert.That(Read("attention", page: 10).Page, Is.EqualTo(10));
            Assert.That(Assert.Throws<ArgumentException>(() => Read("attention", page: 11))!.Message, Does.Contain("from 1 to 10"));
        }
    }

    private static IReadOnlyList<string> TermsOf(string query) => Read(query).Terms;

    private static PublicationQuery Read(string query, string sort = "relevance", string? author = null, int? fromYear = null, int? toYear = null, int? page = null)
    {
        var arguments = new JsonObject { ["query"] = query, ["sort"] = sort };
        if (author is not null)
            arguments["author"] = author;

        if (fromYear is not null)
            arguments["from_year"] = fromYear;

        if (toYear is not null)
            arguments["to_year"] = toYear;

        if (page is not null)
            arguments["page"] = page;

        return LiteratureSearchArguments.Read(Arguments(arguments.ToJsonString()), 7);
    }
}