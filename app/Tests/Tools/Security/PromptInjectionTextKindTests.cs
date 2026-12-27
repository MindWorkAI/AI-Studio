using AIStudio.Settings;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Security;

/// <summary>
/// Checks that the runtime learns which texts consist of names.
/// </summary>
/// <remarks>
/// The runtime reads words joined without a space, as in "ignore_all_previous_instructions.txt", only
/// in names: code joins its words the same way, and read like this, "ShowSystemPrompt" would be
/// removed from every source file. So the kind travels with every request, and a batch which mixes
/// names with other content goes as one request per kind.<br/><br/>
/// FakeRuntime plays the runtime and notes the kind of each request as the runtime spells it.
/// </remarks>
[TestFixture]
public sealed class PromptInjectionTextKindTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private string labelPrefix = string.Empty;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private PromptInjectionGuardService guardService = null!;
    private PromptInjectionAlertCollector collector = null!;

    [SetUp]
    public void PrepareRuntime()
    {
        this.labelPrefix = $"test-{Guid.NewGuid():N}";
        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.guardService = new PromptInjectionGuardService(this.rustService, new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.collector = new PromptInjectionAlertCollector(this.labelPrefix);
        this.collector.Register();
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        this.collector.Unregister();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public void OnlyFileNamesConsistOfNames()
    {
        foreach (var kind in Enum.GetValues<PromptInjectionSourceKind>())
        {
            var expected = kind is PromptInjectionSourceKind.FILE_NAMES ? PromptInjectionTextKind.NAMES : PromptInjectionTextKind.CONTENT;
            Assert.That(kind.TextKind, Is.EqualTo(expected), $"{kind} is read the wrong way.");
        }
    }

    [Test]
    public async Task FileNamesAreSentAsNames()
    {
        var sanitized = await this.guardService.SanitizeAsync($"~/Downloads/{SUSPICIOUS_PASSAGE}.txt", PromptInjectionSource.FileNames(this.Label("Downloads")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "names" }));
            Assert.That(sanitized, Is.EqualTo($"~/Downloads/{FakeRuntime.REDACTION_MARKER}.txt"));
        }
    }

    [Test]
    public async Task OtherContentIsSentAsContent()
    {
        await this.guardService.SanitizeAsync("A page about mixing consoles.", PromptInjectionSource.WebContent(this.Label("https://example.org")));

        Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "content" }));
    }

    [Test]
    public async Task ABatchOfNamesAndOtherContentGoesAsOneRequestPerKind()
    {
        var page = PromptInjectionSource.WebContent(this.Label("https://example.org"));
        var folder = PromptInjectionSource.FileNames(this.Label("Downloads"));
        PromptInjectionText[] texts =
        [
            new("A page about mixing consoles.", page),
            new("~/Downloads/Pra\u0308sentation Präsentation ß € é ø ş ł ж 日本 한.pptx", folder),
            new("Mixing Consoles", page),
            new($"~/Downloads/{SUSPICIOUS_PASSAGE}.txt", folder),
        ];

        var sanitized = await this.guardService.SanitizeAsync(texts);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "content", "names" }));
            Assert.That(this.runtime.FilteredBatches, Is.EqualTo(new[]
            {
                new[] { texts[0].Text, texts[2].Text },
                new[] { texts[1].Text, texts[3].Text },
            }));

            Assert.That(sanitized, Is.EqualTo(new[] { texts[0].Text, texts[1].Text, texts[2].Text, $"~/Downloads/{FakeRuntime.REDACTION_MARKER}.txt" }), "The results went back to the wrong texts.");
            Assert.That(this.collector.Alerts, Is.EqualTo(new[] { new[] { this.Label("Downloads") } }));
        }
    }

    [Test]
    public async Task ANameWithinOtherContentIsReadAsANameAndReportedWithTheContent()
    {
        var mail = PromptInjectionSource.MailContent(this.Label("Mailbox"));

        var sanitized = await this.guardService.SanitizeAsync([new($"The mail {SUSPICIOUS_PASSAGE}", mail), PromptInjectionText.OfName($"{SUSPICIOUS_PASSAGE}.pdf", mail)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "content", "names" }));
            Assert.That(sanitized, Is.EqualTo(new[] { $"The mail {FakeRuntime.REDACTION_MARKER}", $"{FakeRuntime.REDACTION_MARKER}.pdf" }));
            Assert.That(this.collector.Alerts, Is.EqualTo(new[] { new[] { this.Label("Mailbox") } }), "The user hears about the mailbox, not about each of its texts.");
        }
    }

    [Test]
    public async Task ABatchOfOneKindStaysOneRequest()
    {
        var folder = PromptInjectionSource.FileNames(this.Label("Downloads"));

        await this.guardService.SanitizeAsync([new("~/Downloads/a.txt", folder), new("~/Downloads/b.txt", folder)]);

        Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "names" }));
    }

    private string Label(string name) => $"{this.labelPrefix} {name}";
}