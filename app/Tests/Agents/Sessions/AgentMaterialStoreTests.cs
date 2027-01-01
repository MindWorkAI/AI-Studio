using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.RAG;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Agents.Sessions;

/// <summary>
/// Checks how the agent team stores its materials, and that whoever reads one gets all it brings along.
/// </summary>
[TestFixture]
public sealed class AgentMaterialStoreTests
{
    private static readonly ChatRestrictions FROM_MAILS = new(ConfidenceLevel.HIGH, DataSourceSecurity.NOT_SPECIFIED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c"), []);

    private string dataDirectory = string.Empty;

    private AgentStorage storage = null!;

    private AgentMaterialStore store = null!;

    private AgentSession session = null!;

    [SetUp]
    public async Task CreateStoreAsync()
    {
        this.dataDirectory = Path.Join(Path.GetTempPath(), $"ai-studio-materials-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.dataDirectory);
        this.storage = new(NullLogger<AgentStorage>.Instance, new() { DataDirectory = this.dataDirectory });
        this.store = new(this.storage, NullLogger<AgentMaterialStore>.Instance);
        this.session = new() { Name = "A task" };
        await this.storage.CreateSessionAsync(this.session);
    }

    [TearDown]
    public void DeleteDataDirectory() => Directory.Delete(this.dataDirectory, recursive: true);

    private string MaterialFile(string name) => Path.Join(this.storage.GetSessionDirectory(this.session.Key), "materials", name);

    private Task<AgentMaterial> AddAsync(string text, params SourcePassage[] passages) =>
        this.store.AddAsync(this.session, new(AgentMaterialKind.TOOL_RESULT, "A title", text, ChatRestrictions.NONE) { Passages = passages });

    private async Task<List<AgentMaterialPage>> ReadAllPagesAsync(AgentMaterial material)
    {
        List<AgentMaterialPage> pages = [];
        for (var number = 1; await this.store.TryReadPageAsync(this.session.Key, material, number) is { } page; number++)
            pages.Add(page);

        return pages;
    }

    [Test]
    public async Task AMaterialComesBackWithAllItBringsAlong()
    {
        var added = await this.store.AddAsync(this.session, new(AgentMaterialKind.REPORT, "Messe in Köln 日本", "# Köln\r\n\n日本", FROM_MAILS)
        {
            Summary = "Two fairs.",
            ToolId = "web_search",
            RunId = 3,
            StepId = 2,
            Sources = [new("A page", "https://example.org/page", SourceOrigin.TOOL)],
            WebAddressesFromTools = ["https://example.org/page"],
        });

        var found = (await this.store.TryFindAsync(this.session.Key, "m1"))!;
        var page = (await this.store.TryReadPageAsync(this.session.Key, found, 1))!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(added.Id, Is.EqualTo("m1"));
            Assert.That(found.Id, Is.EqualTo("m1"));
            Assert.That(found.Kind, Is.EqualTo(AgentMaterialKind.REPORT));
            Assert.That(found.Title, Is.EqualTo("Messe in Köln 日本"));
            Assert.That(found.Summary, Is.EqualTo("Two fairs."));
            Assert.That(found.ToolId, Is.EqualTo("web_search"));
            Assert.That(found.RunId, Is.EqualTo(3));
            Assert.That(found.StepId, Is.EqualTo(2));
            Assert.That(found.Sources.Single().URL, Is.EqualTo("https://example.org/page"));
            Assert.That(found.WebAddressesFromTools, Is.EqualTo(new[] { "https://example.org/page" }));
            Assert.That(found.Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(found.Restrictions.OutboundData, Is.EqualTo(FROM_MAILS.OutboundData));
            Assert.That(found.PageCount, Is.EqualTo(1));
            Assert.That(page.Text, Is.EqualTo("# Köln\r\n\n日本"));
            Assert.That(page.HasMore, Is.False);
            Assert.That(File.Exists(this.MaterialFile("m1.passages.json")), Is.False, "There are no passages.");
        }
    }

    [Test]
    public async Task EveryMaterialGetsAnIdOfItsOwn()
    {
        var added = await Task.WhenAll(Enumerable.Range(1, 12).Select(number => this.AddAsync($"Text {number}")));

        // What a crash left incomplete is no material, but its number is taken:
        await File.WriteAllTextAsync(this.MaterialFile("m13.md"), "Half a text");
        var afterTheCrash = await this.AddAsync("Another text");

        var list = await this.store.ListForAsync(this.session.Key, ChatRestrictions.NONE);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(added.Select(material => material.Id), Is.EquivalentTo(Enumerable.Range(1, 12).Select(AgentMaterialId.Of)));
            Assert.That(afterTheCrash.Id, Is.EqualTo("m14"));
            Assert.That(await this.store.TryFindAsync(this.session.Key, "m13"), Is.Null);
            Assert.That(list.Materials.Select(material => material.Id), Is.EqualTo(Enumerable.Range(1, 12).Append(14).Select(AgentMaterialId.Of)));
            Assert.That(list.StricterCount, Is.Zero);
        }
    }

    [TestCase("")]
    [TestCase("m")]
    [TestCase("m0")]
    [TestCase("m01")]
    [TestCase("m2")]
    [TestCase("M1")]
    [TestCase("1")]
    [TestCase("r1")]
    [TestCase("m1 ")]
    [TestCase("m1.md")]
    [TestCase("m-1")]
    [TestCase("m+1")]
    [TestCase("m1/../m1")]
    [TestCase("../session")]
    [TestCase("m99999999999999999999")]
    public async Task OnlyAnIdWhichAIStudioGaveFindsAMaterial(string id)
    {
        await this.AddAsync("A text");
        Assert.That(await this.store.TryFindAsync(this.session.Key, id), Is.Null);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(AgentMaterialStore.PAGE_SIZE - 1)]
    [TestCase(AgentMaterialStore.PAGE_SIZE)]
    [TestCase(AgentMaterialStore.PAGE_SIZE + 1)]
    [TestCase((2 * AgentMaterialStore.PAGE_SIZE) - 1)]
    [TestCase(2 * AgentMaterialStore.PAGE_SIZE)]
    [TestCase((3 * AgentMaterialStore.PAGE_SIZE) + 7)]
    public async Task ThePagesTogetherAreTheText(int length)
    {
        // A surrogate pair starts at every odd position, so that one lies across every border of a page:
        var builder = new StringBuilder("ä");
        while (builder.Length < length)
            builder.Append("😀");

        var text = builder.ToString();
        if (text.Length > length)
            text = length is 0 ? string.Empty : $"{text[..^2]}é";

        Assert.That(text, Has.Length.EqualTo(length), "The test made a text of another length.");

        var material = await this.AddAsync(text);
        var pages = await this.ReadAllPagesAsync(material);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(string.Concat(pages.Select(page => page.Text)), Is.EqualTo(text));
            Assert.That(pages, Has.Count.EqualTo(material.PageCount));
            Assert.That(pages.Select(page => page.Number), Is.EqualTo(Enumerable.Range(1, pages.Count)));
            Assert.That(pages.SkipLast(1).Select(page => page.HasMore), Is.All.True);
            Assert.That(pages[^1].HasMore, Is.False);
            Assert.That(pages.Select(page => page.Text.Length), Is.All.LessThanOrEqualTo(AgentMaterialStore.PAGE_SIZE + 1));
            Assert.That(pages.Where(page => page.Text.Length > 0 && (char.IsLowSurrogate(page.Text[0]) || char.IsHighSurrogate(page.Text[^1]))), Is.Empty, "A page holds half a character.");
        }
    }

    [Test]
    public async Task ThereIsNoPageBeyondTheText()
    {
        var material = await this.AddAsync(new('a', AgentMaterialStore.PAGE_SIZE + 1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.store.TryReadPageAsync(this.session.Key, material, 0), Is.Null);
            Assert.That(await this.store.TryReadPageAsync(this.session.Key, material, -1), Is.Null);
            Assert.That(await this.store.TryReadPageAsync(this.session.Key, material, 3), Is.Null);
            Assert.That(await this.store.TryReadPageAsync(this.session.Key, material, int.MaxValue), Is.Null);
        }

        await File.WriteAllTextAsync(this.MaterialFile("m1.md"), "Somebody shortened it.");
        Assert.That(await this.store.TryReadPageAsync(this.session.Key, material, 2), Is.Null);

        File.Delete(this.MaterialFile("m1.md"));
        Assert.That(await this.store.TryReadPageAsync(this.session.Key, material, 1), Is.Null);
    }

    /// <summary>
    /// An answer lists the passages it rests on, and a model which read one page knows nothing of the others.
    /// </summary>
    [Test]
    public async Task APageBringsOnlyThePassagesOnIt()
    {
        var text = string.Concat("First passage.", new string('a', AgentMaterialStore.PAGE_SIZE - 20), "Passage across the border.", new string('b', AgentMaterialStore.PAGE_SIZE), "Last passage.");
        var material = await this.AddAsync(text,
            new SourcePassage { Text = "First passage." },
            new SourcePassage { Text = "Passage across the border." },
            new SourcePassage { Text = "Last passage." },
            new SourcePassage { Text = "Nowhere in the text." },
            new SourcePassage { DataSourceName = "An image which matched." });

        var pages = await this.ReadAllPagesAsync(material);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(material.PassageCount, Is.EqualTo(5));
            Assert.That(pages, Has.Count.EqualTo(3));
            Assert.That(pages[0].Passages.Select(passage => passage.Text), Is.EqualTo(new[] { "First passage.", "Passage across the border.", "Nowhere in the text.", string.Empty }));
            Assert.That(pages[1].Passages.Select(passage => passage.Text), Is.EqualTo(new[] { "Passage across the border.", "Nowhere in the text.", string.Empty }));
            Assert.That(pages[2].Passages.Select(passage => passage.Text), Is.EqualTo(new[] { "Last passage.", "Nowhere in the text.", string.Empty }));
        }
    }

    /// <summary>
    /// The results of most tools are JSON, in which the text of a passage stands escaped.
    /// </summary>
    [Test]
    public async Task PassagesAreFoundInTheJsonOfATool()
    {
        const string PASSAGE = "He said: \"Köln\"\n\tC:\\data 日本 <b>";
        var result = new ToolExecutionResult { JsonContent = new JsonObject { ["filler"] = new string('a', AgentMaterialStore.PAGE_SIZE), ["text"] = PASSAGE } };
        var material = await this.AddAsync(result.ToModelContent(), new SourcePassage { Text = PASSAGE });

        var pages = await this.ReadAllPagesAsync(material);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(pages[0].Passages, Is.Empty);
            Assert.That(pages[1].Passages.Single().Text, Is.EqualTo(PASSAGE));
        }
    }

    [Test]
    public async Task ABrokenFileOfPassagesCostsNotTheText()
    {
        var material = await this.AddAsync("First passage.", new SourcePassage { Text = "First passage." });
        await File.WriteAllTextAsync(this.MaterialFile("m1.passages.json"), "[ {");

        var page = (await this.store.TryReadPageAsync(this.session.Key, material, 1))!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Text, Is.EqualTo("First passage."));
            Assert.That(page.Passages, Is.Empty);
        }
    }

    /// <summary>
    /// The title of a mail may be the secret already, so a run which reads nothing internal yet only learns that there is more.
    /// </summary>
    [Test]
    public async Task ARunOnlySeesTheMaterialsItsRestrictionsAllow()
    {
        await this.store.AddAsync(this.session, new(AgentMaterialKind.TOOL_RESULT, "From the web", "A text", ChatRestrictions.NONE));
        await this.store.AddAsync(this.session, new(AgentMaterialKind.TOOL_RESULT, "Notice of termination", "A text", FROM_MAILS));

        var forEverybody = await this.store.ListForAsync(this.session.Key, ChatRestrictions.NONE);
        var forReadersOfMails = await this.store.ListForAsync(this.session.Key, FROM_MAILS);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(forEverybody.Materials.Select(material => material.Title), Is.EqualTo(new[] { "From the web" }));
            Assert.That(forEverybody.StricterCount, Is.EqualTo(1));
            Assert.That(forReadersOfMails.Materials.Select(material => material.Title), Is.EqualTo(new[] { "From the web", "Notice of termination" }));
            Assert.That(forReadersOfMails.StricterCount, Is.Zero);
        }
    }

    /// <summary>
    /// Nobody may take a material for public only because its file says nothing about it.
    /// </summary>
    [TestCase("{ }")]
    [TestCase("""{ "kind": "REPORT", "title": "A title" }""")]
    [TestCase("""{ "title": "A title", "restrictions": null }""")]
    [TestCase("""{ "title": "A title", "restrictions": { } }""")]
    [TestCase("null")]
    [TestCase("")]
    public async Task AMaterialWhoseRestrictionsNobodyKnowsIsNotHandedOut(string json)
    {
        await this.AddAsync("A text");
        await File.WriteAllTextAsync(this.MaterialFile("m1.json"), json);

        var list = await this.store.ListForAsync(this.session.Key, FROM_MAILS);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.store.TryFindAsync(this.session.Key, "m1"), Is.Null);
            Assert.That(list.Materials, Is.Empty);
        }
    }

    [Test]
    public async Task UnknownRestrictionsCountAsTheStrictestOnes()
    {
        await this.AddAsync("A text");
        var json = (await File.ReadAllTextAsync(this.MaterialFile("m1.json")))
            .Replace("\"provider_confidence\": \"NONE\"", "\"provider_confidence\": \"HIGHER_THAN_HIGH\"")
            .Replace("\"TOOL_RESULT\"", "\"HOLOGRAM\"");
        await File.WriteAllTextAsync(this.MaterialFile("m1.json"), json);

        var material = (await this.store.TryFindAsync(this.session.Key, "m1"))!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json, Does.Contain("HIGHER_THAN_HIGH"), "The test did not change the file.");
            Assert.That(material.Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(material.Kind, Is.EqualTo(AgentMaterialKind.TOOL_RESULT));
            Assert.That((await this.store.ListForAsync(this.session.Key, ChatRestrictions.NONE)).StricterCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ASessionWithoutMaterialsHasNone()
    {
        var list = await this.store.ListForAsync(this.session.Key, ChatRestrictions.NONE);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(list.Materials, Is.Empty);
            Assert.That(list.StricterCount, Is.Zero);
            Assert.That(await this.store.TryFindAsync(this.session.Key, "m1"), Is.Null);
            Assert.That(Directory.Exists(this.MaterialFile(string.Empty)), Is.False);
        }
    }

    [Test]
    public async Task ADeletedSessionGetsNoMaterials()
    {
        await this.storage.DeleteSessionAsync(this.session.Key);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(async () => await this.AddAsync("A text"), Throws.InstanceOf<DirectoryNotFoundException>());
            Assert.That(Directory.Exists(this.storage.GetSessionDirectory(this.session.Key)), Is.False);
        }
    }

    /// <summary>
    /// Older versions read these files as well, see AgentSessionFormatTests.
    /// </summary>
    [Test]
    public void AMaterialIsWrittenAsEver()
    {
        const string JSON = """
            {
              "kind": "REPORT",
              "title": "Messe in Köln",
              "summary": "Two fairs.",
              "tool_id": null,
              "run_id": 3,
              "step_id": null,
              "created_at": "2027-01-01T08:00:00+00:00",
              "character_count": 40000,
              "restrictions": {
                "provider_confidence": "HIGH",
                "data_security": "NOT_SPECIFIED",
                "outbound_data": {
                  "restriction": "ONLY_CONFIGURED_SERVICES",
                  "origin": "MAILBOX",
                  "reference": "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c"
                },
                "web_addresses_written_by_models": []
              },
              "sources": [
                {
                  "title": "A page",
                  "url": "https://example.org/page",
                  "origin": "TOOL"
                }
              ],
              "passage_count": 2,
              "web_addresses_from_tools": [
                "https://example.org/page"
              ]
            }
            """;

        var material = new AgentMaterial
        {
            Id = "m1",
            Kind = AgentMaterialKind.REPORT,
            Title = "Messe in Köln",
            Summary = "Two fairs.",
            RunId = 3,
            CreatedAt = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero),
            CharacterCount = 40_000,
            Restrictions = FROM_MAILS,
            Sources = [new("A page", "https://example.org/page", SourceOrigin.TOOL)],
            PassageCount = 2,
            WebAddressesFromTools = ["https://example.org/page"],
        };

        var written = JsonSerializer.Serialize(material, AgentModeJson.OPTIONS);
        var read = JsonSerializer.Deserialize<AgentMaterial>(JSON, AgentModeJson.OPTIONS)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(written.ReplaceLineEndings("\n"), Is.EqualTo(JSON.ReplaceLineEndings("\n")));
            Assert.That(JsonSerializer.Serialize(read, AgentModeJson.OPTIONS), Is.EqualTo(written));
            Assert.That(read.PageCount, Is.EqualTo(3));
        }
    }
}