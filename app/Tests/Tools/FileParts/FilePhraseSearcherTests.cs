using System.Net;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tests.Tools.FileParts;

/// <summary>
/// Checks that a tool which is no Files tool can search a file: one which AI Studio downloaded, which the model names by an
/// ID, and whose source is a web address. SearchInFileToolTests check how a search goes on and what its hits look like.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class FilePhraseSearcherTests
{
    private const string PHRASE = "Methode ä 日本";

    private const string SHORT_CITATION = "Muster 2026";

    private static readonly MeasuredRoom UNKNOWN_ROOM = MeasuredRoom.Unmeasured(UnmeasuredRoomReason.UNKNOWN_CONTEXT_WINDOW);

    private DownloadedFiles files = null!;

    [SetUp]
    public void Prepare() => this.files = new DownloadedFiles();

    [TearDown]
    public void RestoreApplicationState() => this.files.Dispose();

    [Test]
    public async Task AToolNamesTheFileInItsOwnWayAndAddsItsOwnFields()
    {
        var file = await this.files.StoreAsync("Titel");
        this.files.Runtime.AnswerNextSearch($$"""{"format":"pdf","unit":"page","unit_count":12,"hits":[{"unit":3,"start":40,"end":52,"excerpt":"…Die {{PHRASE}} folgt…","phrase_indexes":[0],"resume_skip_characters":40}],"searched":[{"from":2,"to":5}],"ran_out_of_time":false,"more_follows":true,"failed_pages":[],"findings":[],"redacted_count":0}""");

        var found = await this.SearchAsync(file, new FilePartRequest(2, 5), UNKNOWN_ROOM, SHORT_CITATION);
        var result = Describe(found!, SHORT_CITATION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo($$"""{"id":"W123","format":"pdf","unit":"page","page_count":12,"searched":[{"from":2,"to":5}],"hits":[{"page":3,"excerpt":"…Die {{PHRASE}} folgt…"}],"has_more":true,"next":{"id":"W123","phrases":["{{PHRASE}}"],"from":6},"citation":"Muster 2026"}"""));
            Assert.That(this.files.Runtime.RequestedSearches.Single()["path"], Is.EqualTo(file.Path));
        }
    }

    [Test]
    public async Task ARemovedPassageIsReportedUnderTheAddressOfTheFile()
    {
        var file = await this.files.StoreAsync("Titel");
        this.files.Runtime.AnswerNextSearch($$"""{"format":"text","unit":"line","hits":[],"searched":[{"from":1,"to":1}],"ran_out_of_time":false,"more_follows":false,"failed_pages":[],"findings":[{"rule_id":"instruction_override","category":"override","before":"","removed":"{{DownloadedFiles.SUSPICIOUS_PASSAGE}}","after":""}],"redacted_count":1}""");

        await this.SearchAsync(file, new FilePartRequest(), UNKNOWN_ROOM, SHORT_CITATION);

        Assert.That(this.files.Alerts, Is.EqualTo(new[] { new[] { this.files.Address } }), "The user never saw the file, but knows where it came from.");
    }

    [Test]
    public async Task AFailureNeverNamesThePathOfTheFile()
    {
        var file = await this.files.StoreAsync("Titel");
        this.files.Runtime.AnswerNextSearch("""{"code":"RANGE_OUT_OF_BOUNDS","message":"The part starts at 9, behind the end of the file.","unit":"page","last_unit":4}""", HttpStatusCode.UnprocessableEntity);
        this.files.Runtime.AnswerNextSearch(new JsonObject { ["code"] = "FILE_LOCKED", ["message"] = $"{file.Path} is locked." }.ToJsonString(), HttpStatusCode.UnprocessableEntity);

        var behindTheEnd = await Assert.ThrowsAsync<ArgumentException>(() => this.SearchAsync(file, new FilePartRequest(9), UNKNOWN_ROOM, SHORT_CITATION));
        var locked = await Assert.ThrowsAsync<FileUnreadableException>(() => this.SearchAsync(file, new FilePartRequest(), UNKNOWN_ROOM, SHORT_CITATION));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(behindTheEnd!.Message, Is.EqualTo("Argument 'from' lies behind the end of the file, whose last page is 4."));
            Assert.That(locked!.Message, Is.EqualTo("Another program locks the file, so it cannot be read right now."));
        }
    }

    [TestCase(0)]
    [TestCase(FilePhraseSearcher.LEAST_ROOM_TOKENS - 1)]
    public async Task BelowTheLeastRoomNothingIsSearched(int roomTokens)
    {
        var file = await this.files.StoreAsync("Titel");

        var found = await this.SearchAsync(file, new FilePartRequest(), MeasuredRoom.Of(roomTokens), SHORT_CITATION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.Null);
            Assert.That(this.files.Runtime.ReadFiles, Is.Empty);
        }
    }

    /// <summary>
    /// Checks that a tool passes the whole room and needs to hold nothing back for its own fields.
    /// </summary>
    [Test]
    public async Task WhatTheToolAddsTakesRoomFromTheHits()
    {
        const int ROOM_TOKENS = 600;
        var longCitation = new string('z', 1_200);
        var file = await this.files.StoreAsync("Titel");
        this.files.Runtime.AnswerNextSearch(HitsOnLines(15, excerptLength: 100));
        this.files.Runtime.AnswerNextSearch(HitsOnLines(15, excerptLength: 100));

        var withShortCitation = await this.SearchAsync(file, new FilePartRequest(), MeasuredRoom.Of(ROOM_TOKENS), SHORT_CITATION);
        var withLongCitation = await this.SearchAsync(file, new FilePartRequest(), MeasuredRoom.Of(ROOM_TOKENS), longCitation);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withLongCitation!.Hits, Has.Count.InRange(1, withShortCitation!.Hits.Count - 1));
            Assert.That(FakeRuntime.CountTokens(Describe(withShortCitation, SHORT_CITATION).ToJsonString()), Is.LessThanOrEqualTo(ROOM_TOKENS));
            Assert.That(FakeRuntime.CountTokens(Describe(withLongCitation, longCitation).ToJsonString()), Is.LessThanOrEqualTo(ROOM_TOKENS));
            Assert.That(withLongCitation.Next, Is.EqualTo(new FilePartRequest(withLongCitation.Hits.Count + 1)), "The next call starts at the first hit left out.");
            Assert.That(withLongCitation.Searched, Is.EqualTo(new[] { new FilePartRange(null, 1, withLongCitation.Hits.Count) }));
        }
    }

    [Test]
    public async Task ASearchWhoseFirstHitDoesNotFitFindsNothingToReturn()
    {
        var file = await this.files.StoreAsync("Titel");
        this.files.Runtime.AnswerNextSearch(HitsOnLines(3, excerptLength: 3_000));

        var found = await this.SearchAsync(file, new FilePartRequest(), MeasuredRoom.Of(FilePhraseSearcher.LEAST_ROOM_TOKENS), SHORT_CITATION);

        Assert.That(found, Is.Null);
    }

    private async Task<FoundPhrases?> SearchAsync(FileToRead file, FilePartRequest request, MeasuredRoom room, string citation)
    {
        await using var reportingScope = this.files.BeginCall();
        return await this.files.Searcher.SearchAsync(this.files.Context(), file, [PHRASE], request, room, found => Describe(found, citation), reportingScope, CancellationToken.None);
    }

    /// <summary>
    /// Writes the result as a tool does which names the file by an ID and adds a field of its own.
    /// </summary>
    private static JsonObject Describe(FoundPhrases found, string citation)
    {
        var description = new JsonObject { ["id"] = "W123" };
        FilePartJson.AddHits(description, found, [PHRASE], new JsonObject { ["id"] = "W123" });
        description["citation"] = citation;
        return description;
    }

    /// <summary>
    /// What the runtime answers when it finds one hit on each of the first lines of a file.
    /// </summary>
    private static string HitsOnLines(int count, int excerptLength)
    {
        var hits = Enumerable.Range(1, count).Select(line => (JsonNode)new JsonObject { ["unit"] = line, ["start"] = 0, ["end"] = 7, ["excerpt"] = new string('x', excerptLength), ["phrase_indexes"] = new JsonArray(0), ["resume_skip_characters"] = 0 });
        return new JsonObject
        {
            ["format"] = "text",
            ["unit"] = "line",
            ["hits"] = new JsonArray([..hits]),
            ["searched"] = new JsonArray(new JsonObject { ["from"] = 1, ["to"] = count }),
            ["ran_out_of_time"] = false,
            ["more_follows"] = false,
            ["failed_pages"] = new JsonArray(),
            ["findings"] = new JsonArray(),
            ["redacted_count"] = 0
        }.ToJsonString();
    }
}