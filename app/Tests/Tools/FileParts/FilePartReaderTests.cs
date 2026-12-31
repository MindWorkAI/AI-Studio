using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.RAG;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tests.Tools.FileParts;

/// <summary>
/// Checks that a tool which is no Files tool can read a file in parts: one which AI Studio downloaded, which the model names
/// by an ID, and whose source is a web address. ReadFileToolTests check how a part is read, cut, and continued.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class FilePartReaderTests
{
    private const int MAX_CHARACTERS = 50_000;

    private static readonly MeasuredRoom UNKNOWN_ROOM = MeasuredRoom.Unmeasured(UnmeasuredRoomReason.UNKNOWN_CONTEXT_WINDOW);

    private DownloadedFiles files = null!;

    [SetUp]
    public void Prepare() => this.files = new DownloadedFiles();

    [TearDown]
    public void RestoreApplicationState() => this.files.Dispose();

    [Test]
    public async Task AToolNamesTheFileInItsOwnWayAndAddsItsOwnFields()
    {
        this.files.Runtime.PageBreak = "\f";
        var file = await this.files.StoreAsync("Titel\fMethode ä ß 日本\fErgebnis\fLiteratur");

        var part = await this.ReadAsync(file, new FilePartRequest(2, 3), UNKNOWN_ROOM);
        var result = Describe(part!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo("""{"id":"W123","format":"onenote","unit":"page","page_count":4,"read":[{"from":2,"to":3}],"content":"## Page 2\n\nMethode ä ß 日本\n\n## Page 3\n\nErgebnis","has_more":true,"next":{"id":"W123","from":4},"citation":"Muster 2026"}"""));
            Assert.That(this.files.Runtime.ReadFiles, Is.EqualTo(new[] { file.Path }));
        }
    }

    [Test]
    public async Task AFilePartReadToTheEndNamesNoNextOne()
    {
        var file = await this.files.StoreAsync("eins\nzwei");

        var result = Describe((await this.ReadAsync(file, new FilePartRequest(), UNKNOWN_ROOM))!);

        Assert.That(result.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo("""{"id":"W123","format":"text","unit":"line","read":[{"from":1,"to":2}],"content":"```\n1: eins\n2: zwei\n```","has_more":false,"citation":"Muster 2026"}"""));
    }

    [Test]
    public async Task AProseTextComesAsItWasWrittenWithItsEmptyLines()
    {
        var file = await this.files.StoreAsync("# Übersicht\n\nDie Formel $x_1$ gilt\nauch für 日本.\n\n\n| a | b |\n|---|---|");

        var part = await this.ReadAsync(file with { FormatName = "markdown", IsProse = true }, new FilePartRequest(), UNKNOWN_ROOM);
        var fromTheMiddle = await this.ReadAsync(file with { IsProse = true }, new FilePartRequest(4), UNKNOWN_ROOM);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part!.Content, Is.EqualTo("# Übersicht\n\nDie Formel $x_1$ gilt\nauch für 日本.\n\n| a | b |\n|---|---|"), "A paragraph and a table end where they did, and neither numbers nor a code block get in the way of a formula.");
            Assert.That(part.Facts.Format, Is.EqualTo("markdown"));
            Assert.That(part.Ranges.Single(), Is.EqualTo(new FilePartRange(null, 1, 8)), "The lines still tell where to read on.");
            Assert.That(fromTheMiddle!.Content, Does.StartWith("auch für 日本."));
        }
    }

    [Test]
    public async Task ARemovedPassageIsReportedUnderTheAddressOfTheFile()
    {
        var file = await this.files.StoreAsync($"eins\n{DownloadedFiles.SUSPICIOUS_PASSAGE}\ndrei");

        var part = await this.ReadAsync(file, new FilePartRequest(), UNKNOWN_ROOM);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part!.Content, Does.Contain(FakeRuntime.REDACTION_MARKER).And.Not.Contain(DownloadedFiles.SUSPICIOUS_PASSAGE));
            Assert.That(this.files.Alerts, Is.EqualTo(new[] { new[] { this.files.Address } }), "The user never saw the file, but knows where it came from.");
        }
    }

    [Test]
    public async Task AFailureNeverNamesThePathOfTheFile()
    {
        var file = await this.files.StoreAsync("eins\nzwei");

        var behindTheEnd = await Assert.ThrowsAsync<ArgumentException>(() => this.ReadAsync(file, new FilePartRequest(3), UNKNOWN_ROOM));
        this.files.Runtime.ErrorsOfPart = [$$"""{"code":"NOT_A_VALID_PDF","message":"{{file.Path.Replace(@"\", @"\\")}} is broken.","page_number":null,"detected_format":null}"""];
        var damaged = await Assert.ThrowsAsync<FileUnreadableException>(() => this.ReadAsync(file, new FilePartRequest(), UNKNOWN_ROOM));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(behindTheEnd!.Message, Is.EqualTo("Argument 'from' lies behind the end of the file, whose last line is 2."));
            Assert.That(damaged!.Message, Is.EqualTo("The file is damaged, or its content does not match its type, so it cannot be read."));
        }
    }

    /// <summary>
    /// Checks that a tool which needs room for more than the part, such as a citation, may pass on what is left, down to
    /// nothing.
    /// </summary>
    [TestCase(0)]
    [TestCase(FilePartReader.LEAST_ROOM_TOKENS - 1)]
    public async Task BelowTheLeastRoomNothingIsRead(int roomTokens)
    {
        var file = await this.files.StoreAsync("eins\nzwei");

        var part = await this.ReadAsync(file, new FilePartRequest(), MeasuredRoom.Of(roomTokens));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part, Is.Null);
            Assert.That(this.files.Runtime.ReadFiles, Is.Empty);
        }
    }

    [Test]
    public async Task APartFitsIntoTheRoomWhichTheToolLeavesForIt()
    {
        const int ROOM_TOKENS = 300;
        var file = await this.files.StoreAsync(string.Join('\n', Enumerable.Range(1, 400).Select(number => $"Zeile {number} ä ß 日本")));

        var part = await this.ReadAsync(file, new FilePartRequest(), MeasuredRoom.Of(ROOM_TOKENS));

        var lastRead = part!.Ranges.Single().To;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FakeRuntime.CountTokens(part.Content), Is.LessThanOrEqualTo(ROOM_TOKENS));
            Assert.That(lastRead, Is.InRange(2, 399));
            Assert.That(part.Next, Is.EqualTo(new FilePartRequest(lastRead + 1)));
            Assert.That(this.files.Runtime.RequestedCharacterLimits.Single(), Is.LessThan(MAX_CHARACTERS), "The runtime reads no more than the room could take.");
        }
    }

    [Test]
    public async Task APartOfWhichTooLittleFitsIsNoPart()
    {
        var file = await this.files.StoreAsync(string.Join('\n', Enumerable.Range(1, 400).Select(number => $"Zeile {number}")));

        var part = await this.ReadAsync(file, new FilePartRequest(), MeasuredRoom.Of(FilePartReader.LEAST_ROOM_TOKENS), canCountTokens: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(part, Is.Null, "Without a count, a token is taken to hold one character, so only a few words would fit.");
            Assert.That(this.files.Runtime.ReadFiles, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task APassageNamesThePlaceInTheFileAndItsWebAddress()
    {
        this.files.Runtime.PageBreak = "\f";
        var file = await this.files.StoreAsync("Titel\fMethode\fErgebnis");
        var part = await this.ReadAsync(file, new FilePartRequest(2, 3), UNKNOWN_ROOM);

        var section = part!.Sections.Single();
        var passage = new SourcePassage { SourceUrl = this.files.Address, DataSourceName = "Übersicht", Text = section.Text }.At(part.Facts, section.Range);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(passage.SourceUrl, Is.EqualTo(this.files.Address));
            Assert.That(passage.PageNumber, Is.EqualTo(2));
            Assert.That(passage.EndPageNumber, Is.EqualTo(3));
            Assert.That(passage.Text, Is.EqualTo(part.Content));
        }
    }

    private async Task<FilePartContent?> ReadAsync(FileToRead file, FilePartRequest request, MeasuredRoom room, bool canCountTokens = true)
    {
        await using var reportingScope = this.files.BeginCall();
        return await this.files.Reader.ReadAsync(this.files.Context(canCountTokens), file, request, MAX_CHARACTERS, room, reportingScope, CancellationToken.None);
    }

    /// <summary>
    /// Writes the result as a tool does which names the file by an ID and adds a field of its own.
    /// </summary>
    private static JsonObject Describe(FilePartContent part)
    {
        var description = new JsonObject { ["id"] = "W123" };
        FilePartJson.AddPart(description, part, new JsonObject { ["id"] = "W123" });
        description["citation"] = "Muster 2026";
        return description;
    }
}