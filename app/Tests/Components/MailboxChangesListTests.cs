using AIStudio.Components;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services.MailboxChanges;

using MudBlazor;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks where the user finds what the AI changed in mailboxes, and what the list tells about undoing it.
/// </summary>
/// <remarks>
/// MailboxUndoTests check what undoing does.
/// </remarks>
[TestFixture]
public sealed class MailboxChangesListTests
{
    private static readonly MailChangeAction TO_PROJECTS = MailChangeAction.MoveTo("Projekte");

    private ChangeableMailbox mailbox = null!;
    private AppComponentRenderer renderer = null!;

    [SetUp]
    public async Task CreateMailboxAsync()
    {
        this.mailbox = await ChangeableMailbox.CreateAsync();
        await this.mailbox.SyncAsync();
        this.renderer = new(mailboxChanges: this.mailbox.Service);
        this.renderer.UseMailboxes();
        this.renderer.Settings.ConfigurationData.Mailboxes = [this.mailbox.Sync.Configured!.Value with { Name = "Straße 日本" }];
    }

    [TearDown]
    public async Task DisposeMailboxAsync()
    {
        await this.renderer.DisposeAsync();
        await this.mailbox.DisposeAsync();
    }

    [Test]
    public async Task AnAnswerListsItsOwnChanges()
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);
        await this.ChangeInboxAsync(MailChangeAction.Mark(setSeen: false, setFlagged: true), "schedule");
        var text = TextOf(await this.RenderAsync(shownChangeIds: [moved.ChangeId!.Value]));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Changes the AI made in mailboxes").And.Contain("Moved into the folder 'Projekte'").And.Contain("Mailbox: Straße 日本 · Mails: 2").And.Contain("Undo"));
            Assert.That(text, Does.Not.Contain("Marked").And.Not.Contain("No answer of this chat"));
        }
    }

    [Test]
    public async Task TheEndOfTheChatListsWhatNoAnswerDoes()
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);
        await this.ChangeInboxAsync(MailChangeAction.Mark(setSeen: false, setFlagged: true), "schedule");
        var text = TextOf(await this.RenderAsync(shownChangeIds: [moved.ChangeId!.Value], showsRemaining: true));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("No answer of this chat lists these changes").And.Contain("Marked as unread and flagged"));
            Assert.That(text, Does.Not.Contain("Moved into"));
        }
    }

    /// <remarks>
    /// The copy of a chat has the same answers with the same ids, but the mails are the business of the original.
    /// </remarks>
    [Test]
    public async Task AnotherChatListsNothing([Values] bool showsRemaining)
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);

        Assert.That(TextOf(await this.RenderAsync([moved.ChangeId!.Value], showsRemaining, Guid.NewGuid())), Is.Empty);
    }

    [Test]
    public async Task AChangeInADeletedMailboxCannotBeUndone()
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);
        this.renderer.UseMailboxes();
        var text = TextOf(await this.RenderAsync([moved.ChangeId!.Value]));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("The mailbox is no longer configured."));
            Assert.That(this.renderer.Find<MudButton>(), Is.Empty);
        }
    }

    [Test]
    public async Task WhileAChangeIsUndoneItsProgressShowsAndTheUserCanStop()
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);
        var html = string.Empty;
        this.mailbox.Sync.Mailbox.BeforeChange = _ => html = this.RenderAsync([moved.ChangeId!.Value]).GetAwaiter().GetResult();
        await this.mailbox.UndoAsync(moved);
        var text = TextOf(html);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Changing back: 0 of 2").And.Contain("Stop"));
            Assert.That(text, Does.Not.Contain("Undo"));
        }
    }

    [Test]
    public async Task OnceEveryMailIsBackNothingIsLeftToUndo()
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);
        var text = TextOf(await this.RenderAsync([moved.ChangeId!.Value], undo: moved));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Mails: 2 · Changed back: 2"));
            Assert.That(text, Does.Not.Contain("Undo").And.Not.Contain("Stop"));
            Assert.That(this.renderer.Find<MudAlert>(), Is.Empty);
        }
    }

    [Test]
    public async Task MailsWhichStayedAreExplainedAndCanBeTriedAgain()
    {
        var moved = await this.ChangeInboxAsync(TO_PROJECTS);
        this.mailbox.Sync.Mailbox.RefusesConnections = true;
        var text = TextOf(await this.RenderAsync([moved.ChangeId!.Value], undo: moved));

        Assert.That(text, Does.Contain("Mails: 2 The connection to the mail server failed. Not changed back yet: 2").And.Contain("Undo"));
    }

    [Test]
    public void TheQuestionNamesOnlyWhatMatters()
    {
        var all = MailboxChangeTexts.AskToUndo(TO_PROJECTS, new(1_250, 3, 4));
        var simple = MailboxChangeTexts.AskToUndo(MailChangeAction.Mark(setSeen: true, setFlagged: null), new(2, 0, 0));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(all, Does.StartWith("Should AI Studio move these mails back into the folders they came from?\n\n- Mails: 1,250\n- Meanwhile in another folder, where they stay: 3\n- No longer in the index: 4."));
            Assert.That(simple, Is.EqualTo("Should AI Studio mark these mails again the way they were before?\n\n- Mails: 2"));
        }
    }

    [TestCase(true, true, "Marked as read and flagged")]
    [TestCase(true, false, "Marked as read, and the flag removed")]
    [TestCase(false, true, "Marked as unread and flagged")]
    [TestCase(false, false, "Marked as unread, and the flag removed")]
    [TestCase(true, null, "Marked as read")]
    [TestCase(false, null, "Marked as unread")]
    [TestCase(null, true, "Flagged")]
    [TestCase(null, false, "Flag removed")]
    public void EveryWayToMarkMailsIsNamed(bool? setSeen, bool? setFlagged, string text) => Assert.That(MailboxChangeTexts.DescribeAction(MailChangeAction.Mark(setSeen, setFlagged)), Is.EqualTo(text));

    private async Task<MailboxChangeOutcome> ChangeInboxAsync(MailChangeAction action, params string[] subjects) =>
        await this.mailbox.ChangeAsync(action, subjects.Length > 0 ? await this.mailbox.FindMailsAsync(subjects) : await this.mailbox.GetMailIdsInAsync("INBOX"));

    /// <summary>
    /// Renders the list.
    /// </summary>
    /// <param name="shownChangeIds">The changes the answers show.</param>
    /// <param name="showsRemaining">Whether the list stands at the end of the chat.</param>
    /// <param name="chatId">The chat, or null for the one the changes were made in.</param>
    /// <param name="undo">The change to undo while the list is there, or null.</param>
    private Task<string> RenderAsync(IReadOnlyCollection<Guid> shownChangeIds, bool showsRemaining = false, Guid? chatId = null, MailboxChangeOutcome? undo = null)
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(MailboxChangesList.ChatId)] = chatId ?? this.mailbox.ChatId,
            [nameof(MailboxChangesList.ChangeIds)] = shownChangeIds,
            [nameof(MailboxChangesList.ShowsRemaining)] = showsRemaining,
        };

        return this.renderer.RenderAsync<MailboxChangesList>(parameters, async () =>
        {
            if (undo is null)
                return;

            // The list reads the journal once more when the undoing ends, and hands the entry a new overview:
            var entry = this.renderer.Find<MailboxChangeEntry>().Single();
            var before = entry.Overview;
            await this.mailbox.UndoAsync(undo);
            for (var attempt = 0; attempt < 500 && ReferenceEquals(entry.Overview, before); attempt++)
                await Task.Delay(TimeSpan.FromMilliseconds(10));
        });
    }
}