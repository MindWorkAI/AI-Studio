using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how the texts of a mail pass the prompt injection filter.
/// </summary>
/// <remarks>
/// Whoever writes a mail names its attachments. FakeRuntime plays the runtime and notes which texts it
/// was asked to read as names.
/// </remarks>
[TestFixture]
public sealed class MailTextsTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private PromptInjectionGuardService guardService = null!;

    [SetUp]
    public void PrepareRuntime()
    {
        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.guardService = new PromptInjectionGuardService(this.rustService, new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
    }

    [TearDown]
    public void StopRuntime()
    {
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task NamesAreReadAsNamesAndEveryTextKeepsItsIndex()
    {
        var mailbox = new DataSourceMailbox { Id = "mailbox", Name = "Mailbox" };
        var texts = new MailTexts();
        var subject = texts.Add("Überweisung ß 日本", mailbox);
        var attachment = texts.AddName($"{SUSPICIOUS_PASSAGE}.pdf", mailbox);
        var passage = texts.Add("The passage", mailbox);
        var address = texts.AddName("Erin <erin@example.org>", mailbox);

        await texts.SanitizeAsync(this.guardService, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "content", "names" }));
            Assert.That(this.runtime.FilteredBatches, Is.EqualTo(new[]
            {
                new[] { "Überweisung ß 日本", "The passage" },
                new[] { $"{SUSPICIOUS_PASSAGE}.pdf", "Erin <erin@example.org>" },
            }));
            Assert.That(new[] { texts[subject], texts[attachment], texts[passage], texts[address] }, Is.EqualTo(new[]
            {
                "Überweisung ß 日本",
                $"{FakeRuntime.REDACTION_MARKER}.pdf",
                "The passage",
                "Erin <erin@example.org>",
            }));
        }
    }
}