using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmations of the tools which read mailboxes say the call is about to do.
/// </summary>
/// <remarks>
/// The model names mailboxes and mails by IDs nobody can read. The confirmation names the mailboxes by the names
/// the user gave them, a mail by its subject, its sender, and when it arrived, and every condition in a sentence of
/// its own. The points in time are shown in the time zone of the user, here UTC.
/// </remarks>
[TestFixture]
public sealed class MailCallDescriptionTests
{
    private const string MAIL_ID = "5e2a9c1f-7b3d-4f8e-a6c4-1d9b0e7f3a52";

    private static readonly DataSourceMailbox WORK = new() { Id = "2b7e4c1a-9d3f-4e8b-a6c5-1f0d8e3b7a92", Name = "Work" };
    private static readonly DataSourceMailbox PRIVATE = new() { Id = "7c1d9e4b-3a8f-4b2e-9d6c-5e0a2f8b1c73", Name = "Private" };
    private static readonly IReadOnlyList<DataSourceMailbox> OFFERED = [WORK, PRIVATE];

    [Test]
    public void ASearchNamesItsMailboxesAndQuery()
    {
        var description = DescribeSearch("""{"query":"budget 2027"}""");

        Assert.That(Show(description), Is.EqualTo("The AI wants to search the mailboxes [Work], [Private] for '[budget 2027]'."));
    }

    [Test]
    public void ASearchWithoutAQueryListsTheNewestMailsOfOneMailbox()
    {
        var description = DescribeSearch($$"""{"mailbox_ids":["{{WORK.Id}}"],"page":2}""");

        Assert.That(Show(description), Is.EqualTo("The AI wants to list the mails of the mailbox '[Work]', the most recently received first. The AI asks for page [2] of the results."));
    }

    [Test]
    public void EveryConditionGetsASentenceOfItsOwn()
    {
        var description = DescribeSearch("""{"from":"alice@example.org","to":"Bob","after":"2026-09-01","before":"2026-09-30T14:30","is_unread":true,"is_flagged":false,"is_encrypted":true,"importance":"high","has_attachments":false,"folder":"Archive/2026"}""");

        Assert.That(Show(description), Is.EqualTo(string.Join(' ',
            "The AI wants to list the mails of the mailboxes [Work], [Private], the most recently received first.",
            "The address or the name of the sender has to contain '[alice@example.org]'.",
            "The address or the name of a recipient has to contain '[Bob]'.",
            "The mails have to be received on [09/01/2026] or later.",
            "The mails have to be received before [09/30/2026 14:30].",
            "The mails have to be unread.",
            "The mails must not be flagged.",
            "The mails have to be encrypted.",
            "The sender has to have marked the mails as of high importance.",
            "The mails must not have any attachments.",
            "The mails have to lie in the folder '[Archive/2026]', not in one of its subfolders.")));
    }

    [TestCase("""{"is_unread":false}""", "The mails have to be read already.")]
    [TestCase("""{"is_flagged":true}""", "The mails have to be flagged.")]
    [TestCase("""{"is_encrypted":false}""", "The mails must not be encrypted.")]
    [TestCase("""{"importance":"low"}""", "The sender has to have marked the mails as of low importance.")]
    [TestCase("""{"importance":"normal"}""", "The mails have to be of normal importance.")]
    [TestCase("""{"has_attachments":true}""", "The mails have to have attachments.")]
    [TestCase("""{"special_folder":"sent"}""", "The mails have to lie in the folder of the sent mails.")]
    [TestCase("""{"special_folder":"drafts"}""", "The mails have to lie in the folder of the drafts.")]
    public void TheOtherSideOfEachConditionIsNamedAsWell(string argumentsJson, string expected) => Assert.That(Show(DescribeSearch(argumentsJson)), Does.EndWith(expected));

    [Test]
    public async Task NobodyIsAskedAboutMailsWithoutAMailbox()
    {
        // A chat without mailboxes decides before any index is read, so the tools need no other of their services:
        var context = Context();
        var retrievalService = new MailboxRetrievalService(context.SettingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance);

        var search = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(new SearchMailsTool(context.SettingsManager, retrievalService, null!, null!, null!, NullLogger<SearchMailsTool>.Instance), """{"query":"budget"}""", context);
        var count = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(new CountMailsTool(context.SettingsManager, retrievalService, null!, null!, NullLogger<CountMailsTool>.Instance), "{}", context);
        var folders = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(new ListMailFoldersTool(context.SettingsManager, retrievalService, null!, null!, NullLogger<ListMailFoldersTool>.Instance), "{}", context);
        var reading = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(new ReadMailTool(context.SettingsManager, retrievalService, null!, null!, NullLogger<ReadMailTool>.Instance), $$"""{"mail_id":"{{MAIL_ID}}"}""", context);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(search, Is.EqualTo("No mailbox can be searched in this chat right now."));
            Assert.That(count, Is.EqualTo("No mailbox can be counted in this chat right now."));
            Assert.That(folders, Is.EqualTo("No mailbox can be read in this chat right now."));
            Assert.That(reading, Is.EqualTo("No mailbox can be read in this chat right now."));
        }
    }

    [Test]
    public void AMailboxNotOfferedIsRefusedHereAsWell() =>
        Assert.That(() => DescribeSearch("""{"mailbox_ids":["11111111-1111-1111-1111-111111111111"]}"""), Throws.ArgumentException);

    [TestCase("{}", "The AI wants to count the mails in the mailboxes [Work], [Private].")]
    [TestCase("""{"group_by":"folder","is_unread":true}""", "The AI wants to count the mails in the mailboxes [Work], [Private]. The mails have to be unread. The AI wants the number of each mailbox broken down by folders.")]
    [TestCase("""{"mailbox_ids":["7c1d9e4b-3a8f-4b2e-9d6c-5e0a2f8b1c73"],"group_by":"sender"}""", "The AI wants to count the mails in the mailbox '[Private]'. The AI wants the number of each mailbox broken down by senders.")]
    public void ACountNamesItsMailboxesConditionsAndGroups(string argumentsJson, string expected)
    {
        var description = CountMailsTool.DescribeRequest(CountMailsTool.ReadRequest(Arguments(argumentsJson), OFFERED, TimeZoneInfo.Utc), TimeZoneInfo.Utc);

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [TestCase("{}", "The AI wants to list folders of the mailboxes [Work], [Private].")]
    [TestCase("""{"name":"invoices 2026"}""", "The AI wants to list folders of the mailboxes [Work], [Private]. The path of each folder has to contain all words of '[invoices 2026]'.")]
    [TestCase("""{"mailbox_ids":["7c1d9e4b-3a8f-4b2e-9d6c-5e0a2f8b1c73"],"page":3}""", "The AI wants to list folders of the mailbox '[Private]'. The AI asks for page [3] of the folders.")]
    public void AListOfFoldersNamesItsMailboxesAndWords(string argumentsJson, string expected) =>
        Assert.That(Show(ListMailFoldersTool.DescribeRequest(ListMailFoldersTool.ReadRequest(Arguments(argumentsJson), OFFERED))), Is.EqualTo(expected));

    [Test]
    public void AReadingNamesTheMailByItsSubjectSenderAndArrival()
    {
        var description = ReadMailTool.DescribeReading(Reading("Budget 2027 ä ß € é ø ş ł ж 日本 한"), ReadMailTool.ReadRequest(Arguments($$"""{"mail_id":"{{MAIL_ID}}"}""")), TimeZoneInfo.Utc);

        Assert.That(Show(description), Is.EqualTo("The AI wants to read the mail '[Budget 2027 ä ß € é ø ş ł ж 日本 한]' in the mailbox '[Work]'. The mail is from [Alice <alice@example.org>] and was received on [09/01/2026 08:00]."));
    }

    [Test]
    public void AReadingOfAnAttachmentWithTheHeadersAndAFurtherPageSaysSo()
    {
        var description = ReadMailTool.DescribeReading(Reading("Budget", new string('a', 2 * ReadMailTool.MAX_PAGE_CHARACTERS + 1)), ReadMailTool.ReadRequest(Arguments($$"""{"mail_id":"{{MAIL_ID}}","attachment":2,"include_headers":true,"page":3}""")), TimeZoneInfo.Utc);

        Assert.That(Show(description), Does.EndWith("Instead of the text of the mail, the AI wants to read its attachment '[forecast.xlsx]'. The AI also wants to read the complete header block of the mail. The AI asks for page [3] of the text."));
    }

    [Test]
    public void AMailWithoutASubjectIsNamedAsSuch()
    {
        var description = ReadMailTool.DescribeReading(Reading("  "), ReadMailTool.ReadRequest(Arguments($$"""{"mail_id":"{{MAIL_ID}}"}""")), TimeZoneInfo.Utc);

        Assert.That(Show(description), Does.StartWith("The AI wants to read a mail without a subject in the mailbox '[Work]'."));
    }

    [Test]
    public void APageBehindTheEndIsRefusedHereAsWell() =>
        Assert.That(() => ReadMailTool.DescribeReading(Reading("Budget"), ReadMailTool.ReadRequest(Arguments($$"""{"mail_id":"{{MAIL_ID}}","page":2}""")), TimeZoneInfo.Utc), Throws.ArgumentException.With.Message.Contains("'page' must be at most 1 for this mail"));

    [Test]
    public void AnAttachmentWhichTheMailLacksIsRefusedHereAsWell() =>
        Assert.That(() => ReadMailTool.DescribeReading(Reading("Budget"), ReadMailTool.ReadRequest(Arguments($$"""{"mail_id":"{{MAIL_ID}}","attachment":3}""")), TimeZoneInfo.Utc), Throws.ArgumentException);

    private static ToolCallDescription DescribeSearch(string argumentsJson) => SearchMailsTool.DescribeRequest(SearchMailsTool.ReadRequest(Arguments(argumentsJson), OFFERED, TimeZoneInfo.Utc), TimeZoneInfo.Utc);

    private static MailReading Reading(string subject, string forecast = "The forecast.")
    {
        var received = new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);
        var addresses = new[] { new MailAddressRecord(MailAddressRole.FROM, "alice@example.org", "Alice") };
        MailPartRecord[] parts =
        [
            new(MailPartKind.BODY, string.Empty, "text/plain", 9, "The text.", MailPartTextState.EXTRACTED),
            new(MailPartKind.ATTACHMENT, "budget.pdf", "application/pdf", 1_024, "The budget.", MailPartTextState.EXTRACTED),
            new(MailPartKind.ATTACHMENT, "forecast.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 2_048, forecast, MailPartTextState.EXTRACTED),
        ];

        var mail = new MailRecord(MAIL_ID, "mail@example.org", string.Empty, [], null, received, MailImportance.NORMAL, MailEncryptionKind.NONE, "mail-hash", received, addresses, parts, [new MailLocationRecord("INBOX", 1, new MailFlags(true, false, false))]);
        var summary = new MailSummary(MAIL_ID, subject, received, null, "mail@example.org", string.Empty, addresses, ["INBOX"], new MailFlags(true, false, false), MailImportance.NORMAL, MailEncryptionKind.NONE, ["budget.pdf", "forecast.xlsx"]);
        return new MailReading(WORK, summary, mail, null, []);
    }
}