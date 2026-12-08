using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks from where Read Web Page reads documents such as PDFs.
/// </summary>
/// <remarks>
/// Much of what an organization knows lies in the documents of its intranet and its wiki, so these
/// are read by default. A public document stays out by default: it is one more way for a stranger
/// to reach the model with text of their choosing.
/// </remarks>
[TestFixture]
public sealed class ReadWebPageDocumentTests
{
    private static readonly Uri WIKI = new("https://wiki.example.org/confluence/");

    [TestCase(DocumentAccess.OFF, true, false, false)]
    [TestCase(DocumentAccess.OFF, false, true, false)]
    [TestCase(DocumentAccess.INTERNAL_ONLY, true, false, true)]
    [TestCase(DocumentAccess.INTERNAL_ONLY, false, false, false)]
    [TestCase(DocumentAccess.INTERNAL_ONLY, false, true, false)]
    [TestCase(DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT, true, false, true)]
    [TestCase(DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT, false, true, true)]
    [TestCase(DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT, false, false, false)]
    [TestCase(DocumentAccess.ALL_ADDRESSES, true, false, true)]
    [TestCase(DocumentAccess.ALL_ADDRESSES, false, false, true)]
    public void TheSettingDecidesFromWhereDocumentsAreRead(DocumentAccess documentAccess, bool isInternal, bool isGivenInChat, bool expected)
    {
        Assert.That(ReadWebPageTool.IsDocumentAllowed(documentAccess, isInternal, isGivenInChat), Is.EqualTo(expected));
    }

    [Test]
    public void APublicDocumentWhoseAddressStandsInTheChatIsReadAtTheLevelOfLinksFromTheChat()
    {
        var url = new Uri("https://example.org/report.pdf");
        Assert.Multiple(() =>
        {
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT, url, false, WIKI, ConfidenceLevel.LOW, isGivenInChat: true), Is.True, "A public document needs no High-confidence provider.");
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT, url, false, WIKI, ConfidenceLevel.HIGH, isGivenInChat: false), Is.False, "An address the model chose itself is refused, whatever the provider.");
        });
    }

    [Test]
    public void AnInternalDocumentGivenInTheChatStillNeedsAHighConfidenceProvider()
    {
        var url = new Uri("https://wiki.example.org/confluence/download/attachments/42/guideline.pdf");
        var exception = Assert.Throws<WebPageAccessBlockedException>(() => ReadWebPageTool.MayReadDocument(DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT, url, false, WIKI, ConfidenceLevel.MEDIUM, isGivenInChat: true));
        Assert.That(exception!.Reason, Is.EqualTo(WebPageAccessBlockReason.INSUFFICIENT_PROVIDER_CONFIDENCE));
    }

    [Test]
    public void TheInstructionsNameTheLinksOfTheChat()
    {
        var withWiki = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.ON, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT);
        var withoutWiki = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.ON, OutboundDataRestriction.UNRESTRICTED, wiki: null, documentAccess: DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT);
        Assert.Multiple(() =>
        {
            Assert.That(withWiki, Does.Contain("the wiki configured in AI Studio").And.Contain("stands word for word in the chat"));
            Assert.That(withoutWiki, Does.Contain("only when their address stands word for word in the chat"), "Without internal sources, the links of the chat still count.");
        });
    }

    [TestCase(null, DocumentAccess.INTERNAL_ONLY)]
    [TestCase("", DocumentAccess.INTERNAL_ONLY)]
    [TestCase("INTERNAL_AND_LINKS_FROM_CHAT", DocumentAccess.INTERNAL_AND_LINKS_FROM_CHAT)]
    [TestCase("ALL_ADDRESSES", DocumentAccess.ALL_ADDRESSES)]
    [TestCase("OFF", DocumentAccess.OFF)]
    [TestCase("EVERYTHING", DocumentAccess.OFF)]
    [TestCase("2", DocumentAccess.OFF)]
    public void AValueWhichNamesNoChoiceReadsAsOff(string? configuredValue, DocumentAccess expected)
    {
        Assert.That(ReadWebPageTool.ReadDocumentAccess(configuredValue), Is.EqualTo(expected), "A guess too loose would let the AI read documents nobody allowed.");
    }

    [TestCase("https://wiki.example.org/confluence/download/attachments/42/guideline.pdf", false, true)]
    [TestCase("https://example.org/report.pdf", false, false)]
    [TestCase("https://intranet.example.org/files/form.docx", true, true)]
    public void ADocumentOfTheWikiIsInternalWhateverItsAddress(string address, bool reachedNonPublicAddress, bool expected)
    {
        Assert.That(ReadWebPageTool.IsInternalAddress(new Uri(address), reachedNonPublicAddress, WIKI), Is.EqualTo(expected));
    }

    [Test]
    public void AnInternalDocumentOnAPublicAddressNeedsAHighConfidenceProvider()
    {
        var url = new Uri("https://wiki.example.org/confluence/download/attachments/42/guideline.pdf");

        var exception = Assert.Throws<WebPageAccessBlockedException>(() => ReadWebPageTool.MayReadDocument(DocumentAccess.INTERNAL_ONLY, url, false, WIKI, ConfidenceLevel.MEDIUM));
        var exceptionForAllAddresses = Assert.Throws<WebPageAccessBlockedException>(() => ReadWebPageTool.MayReadDocument(DocumentAccess.ALL_ADDRESSES, url, false, WIKI, ConfidenceLevel.MEDIUM));

        Assert.Multiple(() =>
        {
            Assert.That(exception!.Reason, Is.EqualTo(WebPageAccessBlockReason.INSUFFICIENT_PROVIDER_CONFIDENCE), "The wiki is internal even on a public address.");
            Assert.That(exceptionForAllAddresses!.Reason, Is.EqualTo(WebPageAccessBlockReason.INSUFFICIENT_PROVIDER_CONFIDENCE), "Allowing every address does not lift the confidence check.");
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.INTERNAL_ONLY, url, false, WIKI, ConfidenceLevel.HIGH), Is.True);
        });
    }

    [Test]
    public void APublicDocumentNeedsNoHighConfidenceProvider()
    {
        var url = new Uri("https://example.org/report.pdf");
        Assert.Multiple(() =>
        {
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.ALL_ADDRESSES, url, false, WIKI, ConfidenceLevel.LOW), Is.True);
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.INTERNAL_ONLY, url, false, WIKI, ConfidenceLevel.HIGH), Is.False, "Refused by the setting, whatever the provider.");
        });
    }

    [Test]
    public void TheInstructionsNameWhereDocumentsAreRead()
    {
        var internalOnly = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, ["intranet.example.org"], documentAccess: DocumentAccess.INTERNAL_ONLY);
        var allAddresses = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.ALL_ADDRESSES);
        var off = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.OFF);

        Assert.Multiple(() =>
        {
            Assert.That(internalOnly, Does.Contain("return their text only when they come from the wiki and the internal hosts configured in AI Studio"));
            Assert.That(allAddresses, Does.Contain("return their text as well"));
            Assert.That(off, Does.Contain("cannot be read"));
        });
    }

    [Test]
    public void WithoutWikiAndAllowedHostsNoDocumentIsInternal()
    {
        var instructions = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, wiki: null, documentAccess: DocumentAccess.INTERNAL_ONLY);
        Assert.That(instructions, Does.Contain("cannot be read"), "The model must not spend its calls on documents which are refused anyway.");
    }

    [TestCase("documentAccess", "EVERYTHING")]
    [TestCase("maxDocumentMegabytes", "500")]
    [TestCase("maxDocumentMegabytes", "0")]
    public async Task AnInvalidDocumentSettingIsReported(string fieldName, string value)
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);
        var state = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string> { [fieldName] = value });

        Assert.That(state?.IsConfigured, Is.False);
    }

    [TestCase("documentAccess", "ALL_ADDRESSES")]
    [TestCase("documentAccess", "INTERNAL_AND_LINKS_FROM_CHAT")]
    [TestCase("maxDocumentMegabytes", "200")]
    public async Task AValidDocumentSettingIsAccepted(string fieldName, string value)
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);
        var state = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string> { [fieldName] = value });

        Assert.That(state, Is.Null);
    }
}