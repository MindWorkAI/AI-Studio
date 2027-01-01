using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.Perplexity;
using AIStudio.Tools;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks what of the search results of Perplexity becomes a source.
/// </summary>
[TestFixture]
public sealed class PerplexitySourcesTests
{
    [TestCase("""{ "title": "Written by others", "authors": [ "Erika Musterfrau" ] }""")]
    [TestCase("\"[1]\"")]
    [TestCase("[ 1, 2 ]")]
    [TestCase("null")]
    public void TheAnswerFillsNoBibliographicReference(string reference)
    {
        var source = ReadSource($$"""{ "title": "A paper", "url": "https://arxiv.org/abs/2305.06983v2", "reference": {{reference}} }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Title, Is.EqualTo("A paper"));
            Assert.That(source.Origin, Is.EqualTo(SourceOrigin.LLM));
            Assert.That(source.Reference, Is.Null, "Nobody filtered what the answer says there.");
        }
    }

    [Test]
    public void AToolMayDescribeWhatPerplexityFound()
    {
        List<Source> sources = [ReadSource("""{ "title": "A paper", "url": "https://arxiv.org/abs/2305.06983v2" }""")];

        sources.MergeSources([new Source("A paper", "https://arxiv.org/abs/2305.06983v2", SourceOrigin.TOOL) { Reference = new() { Title = "A paper", Year = 2023 } }]);

        Assert.That(sources.Single().Reference!.Year, Is.EqualTo(2023));
    }

    private static Source ReadSource(string searchResult)
    {
        var line = JsonSerializer.Deserialize<ResponseStreamLine>($$"""{ "id": "1", "choices": [], "search_results": [ {{searchResult}} ] }""", ProviderJsonOptions.OPTIONS);
        return (Source)line.GetSources().Single();
    }
}