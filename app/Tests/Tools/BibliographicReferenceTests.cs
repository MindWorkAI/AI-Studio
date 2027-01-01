using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tools;
using AIStudio.Tools.RAG;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that the bibliographic reference of a source survives in a chat, and that merging sources completes it without
/// touching anything else.
/// </summary>
[TestFixture]
public sealed class BibliographicReferenceTests
{
    private const string PAPER_ADDRESS = "https://arxiv.org/abs/2305.06983v2";
    private const string LICENSE = "https://creativecommons.org/licenses/by/4.0/";

    private static readonly BibliographicReference REFERENCE = new()
    {
        Type = BibliographicReferenceType.PREPRINT,
        Title = "Active Retrieval Augmented Generation",
        Authors = ["Zhengbao Jiang", "Łukasz Müller", "山中伸弥"],
        AuthorCount = 9,
        Year = 2023,
        ArxivId = "2305.06983",
        Version = "2",
        Venue = "Adv.Theor.Math.Phys.2:231-252,1998",
        Doi = "10.1023/A:1026654312961",
        License = LICENSE,
    };

    [Test]
    public void AChatKeepsEveryFactAboutAPaper()
    {
        var loaded = StoreAndLoad(new("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE }).Reference!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.Authors, Is.EqualTo(REFERENCE.Authors));
            Assert.That(loaded with { Authors = REFERENCE.Authors }, Is.EqualTo(REFERENCE));
        }
    }

    [Test]
    public void ASourceWithoutAReferenceIsStoredAsBefore()
    {
        var source = SourceJsonOf(ToJson(new("A web page", "https://example.org/", SourceOrigin.TOOL)));

        Assert.That(source.ToJsonString(), Is.EqualTo("""{"title":"A web page","url":"https://example.org/","origin":"TOOL"}"""));
    }

    [Test]
    public void WhatNobodyKnowsIsNotStored()
    {
        var reference = SourceJsonOf(ToJson(new("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = new() { Title = "A paper" } }))["reference"]!.AsObject();

        Assert.That(reference.Select(entry => entry.Key), Is.EqualTo(new[] { "type", "title", "authors", "author_count" }));
    }

    [Test]
    public void ATypeFromANewerVersionCostsOnlyItself()
    {
        var chat = ToJson(new("A data set", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE });
        SourceJsonOf(chat)["reference"]!["type"] = "HOLOGRAM";
        SourceJsonOf(chat)["reference"]!["resolution"] = new JsonObject { ["dpi"] = 300 };

        var loaded = Load(chat).Reference!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.Type, Is.EqualTo(BibliographicReferenceType.UNKNOWN));
            Assert.That(loaded with { Type = REFERENCE.Type, Authors = REFERENCE.Authors }, Is.EqualTo(REFERENCE));
        }
    }

    [Test]
    public void ReadingAPaperAddsItsLicenseToTheEntryOfTheSearch()
    {
        List<Source> sources =
        [
            new("A web page", "https://example.org/", SourceOrigin.TOOL),
            new("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE with { License = null } },
        ];

        sources.MergeSources([new Source("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE }]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sources, Has.Count.EqualTo(2));
            Assert.That(sources[0].Reference, Is.Null);
            Assert.That(sources[1].Reference, Is.EqualTo(REFERENCE));
        }
    }

    [Test]
    public void APaperTheModelNamedFirstGetsItsReferenceAndStaysWhereItIs()
    {
        List<Source> sources = [new("[2305.06983] Some title - arXiv", PAPER_ADDRESS, SourceOrigin.LLM), new("A web page", "https://example.org/", SourceOrigin.LLM)];

        sources.MergeSources([new Source("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE }]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sources, Has.Count.EqualTo(2), "The text of the answer may already name [1] and [2].");
            Assert.That(sources[0], Is.EqualTo(new Source("[2305.06983] Some title - arXiv", PAPER_ADDRESS, SourceOrigin.LLM) { Reference = REFERENCE }));
        }
    }

    [Test]
    public void WhatIsKnownAlreadyWins()
    {
        var other = new BibliographicReference { Type = BibliographicReferenceType.PREPRINT, Title = "Another title", Authors = ["Erika Musterfrau"], AuthorCount = 1, Year = 1999, ArxivId = "9999.99999", Version = "7", Venue = "Another journal", Doi = "10.1000/other", License = "https://example.org/license" };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(REFERENCE.CompleteWith(other), Is.EqualTo(REFERENCE));
            Assert.That(new BibliographicReference().CompleteWith(other), Is.EqualTo(other));
            Assert.That((REFERENCE with { Authors = [], AuthorCount = 0 }).CompleteWith(other).AuthorCount, Is.EqualTo(1), "The authors and their number come from the same reference.");
        }
    }

    [Test]
    public void TwoVersionsOfAPaperStayTwoSources()
    {
        List<Source> sources = [new("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE }];

        sources.MergeSources([new Source("A paper", "https://arxiv.org/abs/2305.06983v1", SourceOrigin.TOOL) { Reference = REFERENCE with { Version = "1" } }]);

        Assert.That(sources.Select(source => source.Reference!.Version), Is.EqualTo(new[] { "2", "1" }));
    }

    /// <summary>
    /// The user interface may be reading the sources while a tool adds to them, and a message shows again only when it gets
    /// another list, see ContentBlockComponent.CreateRenderHash.
    /// </summary>
    [Test]
    public void AnAnswerReplacesItsListRatherThanChangingASource()
    {
        var source = new Source("A paper", PAPER_ADDRESS, SourceOrigin.TOOL) { Reference = REFERENCE with { License = null } };
        var answer = new ContentText();
        answer.AddSources([source], [source.ToPaperPassage("The abstract.")]);
        var before = answer.Sources;

        answer.AddSources([source with { Reference = REFERENCE }], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Sources, Is.Not.SameAs(before));
            Assert.That(answer.Sources.Single().Reference!.License, Is.EqualTo(LICENSE));
            Assert.That(before.Single().Reference!.License, Is.Null);
        }
    }

    private static Source StoreAndLoad(Source source) => Load(ToJson(source));

    private static Source Load(JsonNode chat) => JsonSerializer.Deserialize<ChatThread>(chat.ToJsonString(), WorkspaceBehaviour.JSON_OPTIONS)!.Blocks.Single().Content!.Sources.Single();

    private static JsonNode ToJson(Source source)
    {
        var chat = new ChatThread { Blocks = [new() { ContentType = ContentType.TEXT, Role = ChatRole.AI, Content = new ContentText { Text = "An answer.", Sources = [source] } }] };
        return JsonNode.Parse(JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS))!;
    }

    private static JsonObject SourceJsonOf(JsonNode chat) => chat["blocks"]![0]!["content"]!["sources"]![0]!.AsObject();
}