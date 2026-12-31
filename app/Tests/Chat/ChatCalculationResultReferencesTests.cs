using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks which calculation results a chat knows, and what happens to them along with the answers they belong to.
/// </summary>
[TestFixture]
public sealed class ChatCalculationResultReferencesTests
{
    [Test]
    public void AChatKnowsTheResultsOfItsAnswersAndThoseWhichOutliveThem()
    {
        var chat = Chat(Answer("r2"), Answer("r3", "r4"));
        chat.KeptCalculationResults = [Result("r1")];

        Assert.That(IdsOf(chat), Is.EqualTo(new[] { "r1", "r2", "r3", "r4" }));
    }

    [Test]
    public void ADeletedAnswerTakesItsResultsAlong()
    {
        var chat = Chat(Answer("r1"), Answer("r2"));

        chat.Remove(chat.Blocks[^1].Content!);

        Assert.That(IdsOf(chat), Is.EqualTo(new[] { "r1" }));
    }

    [Test]
    public void ARollbackTakesTheResultsOfTheLaterAnswersAlong()
    {
        var chat = Chat(Answer("r1"), Answer("r2"), Answer("r3"));

        chat.RollBackTo(chat.Blocks[0].Content!);

        Assert.That(IdsOf(chat), Is.EqualTo(new[] { "r1" }));
    }

    [Test]
    public void AnIdFromElsewhereWhichIsNoneIsLeftOut()
    {
        var chat = Chat(Answer("r1", "../../settings", "", "r1"));

        Assert.That(IdsOf(chat), Is.EqualTo(new[] { "r1" }));
    }

    [Test]
    public void ACallOfAnAnswerFindsOnlyTheResultsItStored()
    {
        var answer = Answer("r1", "r2", "../../settings");
        answer.KeepStoredResults([Result("r3") with { ToolCallId = "call-r1" }]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.FindStoredResults("call-r1").Select(result => result.Id), Is.EqualTo(new[] { "r1", "r3" }));
            Assert.That(answer.FindStoredResults("call-../../settings"), Is.Empty);
            Assert.That(answer.FindStoredResults("call-r9"), Is.Empty);
        }
    }

    [Test]
    public void TheUserFindsEachResultOfAnAnswerOnceBelowIt()
    {
        var answer = Answer("r2", "../../settings", "r1", "r2");

        Assert.That(answer.FindStoredResults().Select(result => result.Id), Is.EqualTo(new[] { "r2", "r1" }));
    }

    [Test]
    public void AStoredChatKeepsItsResults()
    {
        var chat = Chat(Answer("r2"));
        chat.KeptCalculationResults = [Result("r1")];
        chat.LastCalculationResultNumber = 7;

        var loaded = JsonSerializer.Deserialize<ChatThread>(JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS), WorkspaceBehaviour.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.FindCalculationResults(), Is.EqualTo(chat.FindCalculationResults()));
            Assert.That(loaded.LastCalculationResultNumber, Is.EqualTo(7UL));
        }
    }

    /// <summary>
    /// A newer version of AI Studio may store kinds of results which this one does not know, and read the chat again later on.
    /// </summary>
    [Test]
    public void AResultOfAnUnknownKindIsWrittenAsItWasRead()
    {
        var chat = Chat(Answer("r2"));
        chat.KeptCalculationResults = [Result("r1") with { KindName = "HOLOGRAM" }];
        var written = JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS);

        var loaded = JsonSerializer.Deserialize<ChatThread>(written, WorkspaceBehaviour.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(written, Does.Contain("\"kind\": \"HOLOGRAM\"").And.Contain("\"kind\": \"VECTOR\""));
            Assert.That(JsonSerializer.Serialize(loaded, WorkspaceBehaviour.JSON_OPTIONS), Is.EqualTo(written));
            Assert.That(loaded.FindCalculationResults().Select(result => result.Kind), Is.EqualTo(new[] { CalculationResultKind.UNKNOWN, CalculationResultKind.VECTOR }));
        }
    }

    [TestCase("\"kind\": \"MATRIX\"", CalculationResultKind.MATRIX)]
    [TestCase("\"kind\": \"matrix\"", CalculationResultKind.MATRIX)]
    [TestCase("\"kind\": \"TABLE\"", CalculationResultKind.TABLE)]
    [TestCase("\"kind\": \"HOLOGRAM\"", CalculationResultKind.UNKNOWN)]
    [TestCase("\"kind\": \"7\"", CalculationResultKind.UNKNOWN)]
    [TestCase("\"kind\": \"1\"", CalculationResultKind.UNKNOWN)]
    [TestCase("\"kind\": \"NONE\"", CalculationResultKind.NONE)]
    [TestCase("\"kind\": \"\"", CalculationResultKind.NONE)]
    [TestCase("\"kind\": null", CalculationResultKind.NONE)]
    [TestCase("\"id\": \"r1\"", CalculationResultKind.NONE)]
    public void TheKindFollowsFromTheNameInTheChat(string property, CalculationResultKind expected) =>
        Assert.That(JsonSerializer.Deserialize<StoredCalculationResult>($"{{ {property} }}", WorkspaceBehaviour.JSON_OPTIONS)!.Kind, Is.EqualTo(expected));

    /// <summary>
    /// Compressing a chat compares the references, see ChatCompression.
    /// </summary>
    [Test]
    public void ResultsOfDifferentUnknownKindsAreNotTheSame()
    {
        var hologram = Result("r1") with { KindName = "HOLOGRAM" };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hologram, Is.EqualTo(Result("r1") with { KindName = "HOLOGRAM" }));
            Assert.That(hologram, Is.Not.EqualTo(Result("r1") with { KindName = "TENSOR" }));
            Assert.That(hologram, Is.Not.EqualTo(Result("r1")));
        }
    }

    [Test]
    public void ACopiedAnswerKeepsItsResultsButATemplateDoesNot()
    {
        var block = Chat(Answer("r1")).Blocks.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((ContentText)block.DeepClone().Content!).StoredResults, Is.EqualTo(new[] { Result("r1") }));
            Assert.That(((ContentText)block.CloneApartFromChat().Content!).StoredResults, Is.Empty, "The files belong to the chat, and a template does not take them along.");
            Assert.That(((ContentText)block.Content!).StoredResults, Has.Count.EqualTo(1), "The chat itself keeps the result.");
        }
    }

    [Test]
    public void AnAnswerWhichStartsAnewForgetsItsResults()
    {
        var answer = new ContentText();
        answer.KeepStoredResults([Result("r1")]);

        answer.BeginToolRun();

        Assert.That(answer.StoredResults, Is.Empty);
    }

    /// <summary>
    /// The user may have an answer continued which broke off after its tools stored a result.
    /// </summary>
    [Test]
    public void AnAnswerWhichIsContinuedKeepsItsResults()
    {
        var answer = new ContentText { Text = "The scaled vector is r1, and" };
        answer.KeepStoredResults([Result("r1")]);

        answer.BeginToolRun();
        answer.KeepStoredResults([Result("r2")]);

        Assert.That(answer.StoredResults.Select(result => result.Id), Is.EqualTo(new[] { "r1", "r2" }));
    }

    [TestCase(CalculationResultKind.VECTOR, 40, 1, "r1 (vector with 40 entries)")]
    [TestCase(CalculationResultKind.MATRIX, 12, 1_000, "r1 (12 x 1000 matrix)")]
    [TestCase(CalculationResultKind.NONE, 0, 0, "r1")]
    [TestCase(CalculationResultKind.UNKNOWN, 12, 3, "r1")]
    public void TheModelReadsWhatAResultIs(CalculationResultKind kind, int rowCount, int columnCount, string expected) =>
        Assert.That((Result("r1") with { Kind = kind, RowCount = rowCount, ColumnCount = columnCount }).DescriptionForModel, Is.EqualTo(expected));

    private static ChatThread Chat(params ContentText[] answers) => new()
    {
        ChatId = Guid.NewGuid(),
        Blocks = answers.Select((answer, index) => new ContentBlock
        {
            ContentType = ContentType.TEXT,
            Role = ChatRole.AI,
            Time = DateTimeOffset.UnixEpoch.AddMinutes(index),
            Content = answer,
        }).ToList(),
    };

    private static ContentText Answer(params string[] resultIds) => new() { Text = "Done.", StoredResults = resultIds.Select(Result).ToList() };

    private static StoredCalculationResult Result(string id) => new()
    {
        Id = id,
        ToolCallId = $"call-{id}",
        Name = "result",
        ToolId = "linear_algebra",
        Operation = "scale_vector",
        Kind = CalculationResultKind.VECTOR,
        RowCount = 40,
        ColumnCount = 1,
    };

    private static IEnumerable<string> IdsOf(ChatThread chat) => chat.FindCalculationResults().Select(result => result.Id);
}