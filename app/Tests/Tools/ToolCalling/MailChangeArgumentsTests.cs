using System.Text.Json.Nodes;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how Mark Mails, Move Mails, and Delete Mails read which mails the model picks, and what becomes of them.
/// </summary>
/// <remarks>
/// A call which leaves open what it means would change the wrong mails of a real mailbox. So mails and conditions at
/// once are refused as well as neither of them, which would mean the whole mailbox.
/// </remarks>
[TestFixture]
public sealed class MailChangeArgumentsTests
{
    private const string FIRST_MAIL_ID = "5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52";
    private const string SECOND_MAIL_ID = "9c4b7a2e-1f6d-4b3c-8e5a-0d7f2c9b6e18";

    private static readonly DataSourceMailbox WORK = new() { Id = "2b7e4c1a-9d3f-4e8b-a6c5-1f0d8e3b7a92", Name = "Work" };
    private static readonly DataSourceMailbox PRIVATE = new() { Id = "7c1d9e4b-3a8f-4b2e-9d6c-5e0a2f8b1c73", Name = "Private" };
    private static readonly IReadOnlyList<DataSourceMailbox> OFFERED = [WORK, PRIVATE];

    [Test]
    public void MailsAreMarkedByTheirIds()
    {
        var call = Mark($$"""{"set_read":true,"mail_ids":["{{FIRST_MAIL_ID.ToUpperInvariant()}}"," {{SECOND_MAIL_ID}} ","{{FIRST_MAIL_ID}}"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(call.MailIds, Is.EqualTo(new[] { FIRST_MAIL_ID, SECOND_MAIL_ID }), "Each mail counts once, in the way the index writes its id.");
            Assert.That(call.SetRead, Is.True);
            Assert.That(call.SetFlagged, Is.Null, "What the model leaves out stays as it is.");
            Assert.That(call.Mailboxes, Is.EqualTo(OFFERED), "The ids tell in which mailbox the mails lie.");
        }
    }

    [Test]
    public void ConditionsPickMailsAndSetTheirNewStateAtOnce()
    {
        var call = Mark($$"""{"set_read":true,"set_flagged":false,"is_unread":true,"from":"alice","mailbox_ids":["{{PRIVATE.Id}}"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(call.MailIds, Is.Null);
            Assert.That(call.Conditions.Filter, Is.EqualTo(new MailFilter { IsUnread = true, From = "alice" }));
            Assert.That(call.SetRead, Is.True);
            Assert.That(call.SetFlagged, Is.False);
            Assert.That(call.Mailboxes, Is.EqualTo(new[] { PRIVATE }));
        }
    }

    [TestCase("""{"set_read":true}""", "Either 'mail_ids' or at least one condition")]
    [TestCase("""{"set_read":true,"mail_ids":null,"from":null}""", "Either 'mail_ids' or at least one condition")]
    [TestCase("""{"set_read":true,"mailbox_ids":["2b7e4c1a-9d3f-4e8b-a6c5-1f0d8e3b7a92"]}""", "Either 'mail_ids' or at least one condition")]
    [TestCase("""{"set_read":true,"mail_ids":["5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52"],"folder":"INBOX"}""", "'mail_ids' cannot be combined with conditions")]
    [TestCase("""{"set_read":true,"mail_ids":["5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52"],"is_unread":true}""", "'mail_ids' cannot be combined with conditions")]
    [TestCase("""{"set_read":true,"mail_ids":[]}""", "a list of 1 to 25 strings, but held 0")]
    [TestCase("""{"set_read":true,"mail_ids":["offer"]}""", "must be the mail_id of a mail exactly as search_mails shows it")]
    [TestCase("""{"set_read":true,"mail_ids":[7]}""", "must be the mail_id of a mail exactly as search_mails shows it")]
    [TestCase("""{"is_unread":true}""", "At least one of the arguments 'set_read' and 'set_flagged' is required")]
    [TestCase("""{"set_read":"yes","is_unread":true}""", "'set_read'")]
    public void AMarkWhichLeavesOpenWhatItMeansIsRefused(string argumentsJson, string expected) => Assert.That(Refusal(() => Mark(argumentsJson)), Does.Contain(expected));

    [Test]
    public void MoreMailsThanTheUserCanCheckAreRefused()
    {
        var mailIds = new JsonArray([..Enumerable.Range(0, MailChangeArguments.MAX_MAIL_IDS + 1).Select(_ => (JsonNode?)Guid.NewGuid().ToString("D"))]);

        Assert.That(Refusal(() => Mark(new JsonObject { ["set_read"] = true, ["mail_ids"] = mailIds }.ToJsonString())), Does.Contain("held 26").And.Contain("Leave it out to change every mail which meets the conditions."));
    }

    [Test]
    public void AMoveKeepsTheConditionApartFromTheTarget()
    {
        var call = Move($$"""{"folder":"INBOX","target_folder":" Prüfung März ","mailbox_ids":["{{WORK.Id}}"]}""", OFFERED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(call.Conditions.Folder, Is.EqualTo("INBOX"));
            Assert.That(call.TargetFolder, Is.EqualTo("Prüfung März"));
            Assert.That(call.Mailboxes, Is.EqualTo(new[] { WORK }));
        }
    }

    [Test]
    public void AMoveByConditionsBelongsToOneMailbox()
    {
        const string BY_CONDITION = """{"from":"alice","target_folder":"Archive"}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refusal(() => Move(BY_CONDITION, OFFERED)), Does.Contain("'mailbox_ids' must name exactly one mailbox"));
            Assert.That(Move(BY_CONDITION, [WORK]).Mailboxes, Is.EqualTo(new[] { WORK }), "With a single mailbox, there is nothing to choose.");
            Assert.That(Move($$"""{"mail_ids":["{{FIRST_MAIL_ID}}"],"target_folder":"Archive"}""", OFFERED).Mailboxes, Is.EqualTo(OFFERED), "The ids tell the mailbox.");
        }
    }

    [TestCase("""{"from":"alice"}""")]
    [TestCase("""{"from":"alice","target_folder":" "}""")]
    [TestCase("""{"from":"alice","target_folder":"Archive\nTrash"}""")]
    public void AMoveNeedsATarget(string argumentsJson) => Assert.That(Refusal(() => Move(argumentsJson, [WORK])), Does.Contain("'target_folder'"));

    [Test]
    public void ADeletionByConditionsBelongsToOneMailbox()
    {
        const string BY_CONDITION = """{"from":"alice"}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refusal(() => Delete(BY_CONDITION, OFFERED)), Does.Contain("'mailbox_ids' must name exactly one mailbox").And.Contain("a folder for deleted mails of its own"));
            Assert.That(Delete(BY_CONDITION, [WORK]), Has.Property(nameof(MailChangeCall.IsDeletion)).True.And.Property(nameof(MailChangeCall.Mailboxes)).EqualTo(new[] { WORK }));
            Assert.That(Delete($$"""{"mail_ids":["{{FIRST_MAIL_ID}}"]}""", OFFERED).Mailboxes, Is.EqualTo(OFFERED), "The ids tell the mailbox.");
        }
    }

    [TestCase("{}")]
    [TestCase("""{"mailbox_ids":["2b7e4c1a-9d3f-4e8b-a6c5-1f0d8e3b7a92"]}""")]
    public void NobodyDeletesAWholeMailbox(string argumentsJson) => Assert.That(Refusal(() => Delete(argumentsJson, [WORK])), Does.Contain("Either 'mail_ids' or at least one condition"));

    [Test]
    public void TheMailboxesAreListedByTheirIds()
    {
        var description = MailChangeArguments.DescribeMailboxes("Move mails.", OFFERED);

        Assert.That(description, Does.StartWith("Move mails.\n\n").And.Contain($"- id={WORK.Id}, name='Work'").And.EndWith($"- id={PRIVATE.Id}, name='Private'"));
    }

    [Test]
    public void ReadMailAndTheChangingToolsRefuseAWrongIdAlike() =>
        Assert.That(Refusal(() => ReadMailTool.ReadRequest(Arguments("""{"mail_id":"offer"}"""))), Is.EqualTo($"Argument 'mail_id' must be {Refusal(() => MailToolArguments.ParseMailId("It", "offer"))["It must be ".Length..]}"));

    private static MailChangeCall Mark(string argumentsJson) => MarkMailsTool.ReadRequest(Arguments(argumentsJson), OFFERED, TimeZoneInfo.Utc);

    private static MailChangeCall Move(string argumentsJson, IReadOnlyList<DataSourceMailbox> offeredMailboxes) => MoveMailsTool.ReadRequest(Arguments(argumentsJson), offeredMailboxes, TimeZoneInfo.Utc);

    private static MailChangeCall Delete(string argumentsJson, IReadOnlyList<DataSourceMailbox> offeredMailboxes) => DeleteMailsTool.ReadRequest(Arguments(argumentsJson), offeredMailboxes, TimeZoneInfo.Utc);

    private static string Refusal(Func<object> read) => Assert.Throws<ArgumentException>(() => read())!.Message;
}