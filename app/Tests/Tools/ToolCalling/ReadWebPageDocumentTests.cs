using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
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
    [TestCase(DocumentAccess.ONLY_CONFIGURED_SERVICES, true, false, true)]
    [TestCase(DocumentAccess.ONLY_CONFIGURED_SERVICES, false, false, false)]
    [TestCase(DocumentAccess.ONLY_CONFIGURED_SERVICES, false, true, false)]
    [TestCase(DocumentAccess.ONLY_LINKS_FROM_CHAT, true, false, true)]
    [TestCase(DocumentAccess.ONLY_LINKS_FROM_CHAT, false, true, true)]
    [TestCase(DocumentAccess.ONLY_LINKS_FROM_CHAT, false, false, false)]
    [TestCase(DocumentAccess.UNRESTRICTED, true, false, true)]
    [TestCase(DocumentAccess.UNRESTRICTED, false, false, true)]
    public void TheSettingDecidesFromWhereDocumentsAreRead(DocumentAccess documentAccess, bool isInternal, bool isGivenInChat, bool expected)
    {
        Assert.That(ReadWebPageTool.IsDocumentAllowed(documentAccess, isInternal, isGivenInChat), Is.EqualTo(expected));
    }

    [Test]
    public void APublicDocumentWhoseAddressStandsInTheChatIsReadAtTheLevelOfLinksFromTheChat()
    {
        var url = new Uri("https://example.org/report.pdf");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.ONLY_LINKS_FROM_CHAT, url, false, WIKI, ConfidenceLevel.LOW, isGivenInChat: true), Is.True, "A public document needs no High-confidence provider.");
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.ONLY_LINKS_FROM_CHAT, url, false, WIKI, ConfidenceLevel.HIGH, isGivenInChat: false), Is.False, "An address the model chose itself is refused, whatever the provider.");
        }
    }

    [Test]
    public void AnInternalDocumentGivenInTheChatStillNeedsAHighConfidenceProvider()
    {
        var url = new Uri("https://wiki.example.org/confluence/download/attachments/42/guideline.pdf");
        var exception = Assert.Throws<WebPageAccessBlockedException>(() => ReadWebPageTool.MayReadDocument(DocumentAccess.ONLY_LINKS_FROM_CHAT, url, false, WIKI, ConfidenceLevel.MEDIUM, isGivenInChat: true));
        Assert.That(exception!.Reason, Is.EqualTo(WebPageAccessBlockReason.INTERNAL_DOCUMENT_NEEDS_HIGH_CONFIDENCE));
    }

    [Test]
    public void TheInstructionsNameTheLinksOfTheChat()
    {
        var withWiki = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.ON, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.ONLY_LINKS_FROM_CHAT);
        var withoutWiki = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.ON, OutboundDataRestriction.UNRESTRICTED, wiki: null, documentAccess: DocumentAccess.ONLY_LINKS_FROM_CHAT);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(withWiki, Does.Contain("the wiki configured in AI Studio").And.Contain("stands word for word in the chat"));
            Assert.That(withoutWiki, Does.Contain("only when their address stands word for word in the chat"), "Without internal sources, the links of the chat still count.");
        }
    }

    [TestCase(null, DocumentAccess.ONLY_CONFIGURED_SERVICES)]
    [TestCase("", DocumentAccess.ONLY_CONFIGURED_SERVICES)]
    [TestCase("ONLY_LINKS_FROM_CHAT", DocumentAccess.ONLY_LINKS_FROM_CHAT)]
    [TestCase("UNRESTRICTED", DocumentAccess.UNRESTRICTED)]
    [TestCase("OFF", DocumentAccess.OFF)]
    [TestCase("EVERYTHING", DocumentAccess.OFF)]
    [TestCase("2", DocumentAccess.OFF)]
    public void AValueWhichNamesNoChoiceReadsAsOff(string? configuredValue, DocumentAccess expected)
    {
        Assert.That(ReadWebPageTool.ReadDocumentAccess(configuredValue), Is.EqualTo(expected), "A guess too loose would let the AI read documents nobody allowed.");
    }

    [Test]
    public void TheOptionsCarryTheNamesOfTheOutboundDataRestriction()
    {
        var options = ToolSettingsOptionSources.Resolve(ToolSettingsOptionSources.DOCUMENT_ACCESS).ToDictionary(option => option.Value, option => option.Label);
        var outboundNames = Enum.GetValues<OutboundDataRestriction>().ToDictionary(restriction => restriction.ToString(), restriction => restriction.Name);

        // A configured service means the same in both settings, so an organization reads one wording for both:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.Keys, Is.EquivalentTo(Enum.GetNames<DocumentAccess>()));
            foreach (var (value, name) in outboundNames)
                Assert.That(options[value], Is.EqualTo(name), $"The document option {value} shows the name of the outbound data restriction.");
        }
    }

    [Test]
    public void TheRefusalOfADocumentNamesWhatTheSettingAllows()
    {
        var off = ReadWebPageTool.DescribeDocumentRefusal(DocumentAccess.OFF);
        var configuredServices = ReadWebPageTool.DescribeDocumentRefusal(DocumentAccess.ONLY_CONFIGURED_SERVICES);
        var linksFromChat = ReadWebPageTool.DescribeDocumentRefusal(DocumentAccess.ONLY_LINKS_FROM_CHAT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(off, Does.Contain("switched off"));
            Assert.That(configuredServices, Does.Contain("allowed private hosts").And.Not.Contain("word for word"), "Writing the address into the chat would not help on this level.");
            Assert.That(linksFromChat, Does.Contain("word for word in the chat").And.Contain("the user can write its address into the chat"), "On this level, the user can still let the document through.");
        }
    }

    [TestCase(WebContentKind.DOCUMENT, "https://wiki.example.org/confluence/download/attachments/42/guideline.pdf", false, ConfidenceLevel.NONE, ConfidenceLevel.HIGH)]
    [TestCase(WebContentKind.HTML_PAGE, "https://wiki.example.org/confluence/display/HR/Travel", false, ConfidenceLevel.NONE, ConfidenceLevel.NONE)]
    [TestCase(WebContentKind.DOCUMENT, "https://example.org/report.pdf", false, ConfidenceLevel.NONE, ConfidenceLevel.NONE)]
    [TestCase(WebContentKind.DOCUMENT, "https://intranet.example.org/files/form.docx", true, ConfidenceLevel.HIGH, ConfidenceLevel.HIGH)]
    public void AnInternalDocumentKeepsTheChatWithHighConfidenceProviders(WebContentKind contentKind, string address, bool reachedNonPublicAddress, ConfidenceLevel retrievalConfidence, ConfidenceLevel expected)
    {
        // A wiki on a public address raises nothing for its pages, but for its documents, which were checked against the provider before the download:
        Assert.That(ReadWebPageTool.GetRequiredProviderConfidence(contentKind, new Uri(address), reachedNonPublicAddress, WIKI, retrievalConfidence), Is.EqualTo(expected));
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

        var exception = Assert.Throws<WebPageAccessBlockedException>(() => ReadWebPageTool.MayReadDocument(DocumentAccess.ONLY_CONFIGURED_SERVICES, url, false, WIKI, ConfidenceLevel.MEDIUM));
        var exceptionForAllAddresses = Assert.Throws<WebPageAccessBlockedException>(() => ReadWebPageTool.MayReadDocument(DocumentAccess.UNRESTRICTED, url, false, WIKI, ConfidenceLevel.MEDIUM));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Reason, Is.EqualTo(WebPageAccessBlockReason.INTERNAL_DOCUMENT_NEEDS_HIGH_CONFIDENCE), "The wiki is internal even on a public address.");
            Assert.That(exceptionForAllAddresses!.Reason, Is.EqualTo(WebPageAccessBlockReason.INTERNAL_DOCUMENT_NEEDS_HIGH_CONFIDENCE), "Allowing every address does not lift the confidence check.");
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.ONLY_CONFIGURED_SERVICES, url, false, WIKI, ConfidenceLevel.HIGH), Is.True);
        }
    }

    [Test]
    public async Task TheUserLearnsWhyAnInternalDocumentWasRefusedForTheProvider()
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);
        var collector = new ErrorCollector(ReadWebPageTool.DescribeInternalDocumentRefusal());
        MessageBus.INSTANCE.RegisterComponent(collector);
        MessageBus.INSTANCE.ApplyFilters(collector, [], [Event.SHOW_ERROR]);

        try
        {
            var refusal = await tool.RefuseInternalDocumentAsync(ConfidenceLevel.MEDIUM);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(collector.Count, Is.EqualTo(1), "A wiki on a public address is refused only once its response arrives; without the notice, the user learned why only from the details of the tool call.");
                Assert.That(refusal.Message, Is.EqualTo(ReadWebPageTool.DescribeInternalDocumentRefusal()), "The model learns the same as the user.");
            }
        }
        finally
        {
            MessageBus.INSTANCE.Unregister(collector);
        }
    }

    [Test]
    public void APublicDocumentNeedsNoHighConfidenceProvider()
    {
        var url = new Uri("https://example.org/report.pdf");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.UNRESTRICTED, url, false, WIKI, ConfidenceLevel.LOW), Is.True);
            Assert.That(ReadWebPageTool.MayReadDocument(DocumentAccess.ONLY_CONFIGURED_SERVICES, url, false, WIKI, ConfidenceLevel.HIGH), Is.False, "Refused by the setting, whatever the provider.");
        }
    }

    [Test]
    public void TheInstructionsNameWhereDocumentsAreRead()
    {
        var internalOnly = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, ["intranet.example.org"], documentAccess: DocumentAccess.ONLY_CONFIGURED_SERVICES);
        var allAddresses = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.UNRESTRICTED);
        var off = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.OFF);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(internalOnly, Does.Contain("return their text only when they come from the wiki and the internal hosts configured in AI Studio"));
            Assert.That(allAddresses, Does.Contain("return their text as well"));
            Assert.That(off, Does.Contain("cannot be read"));
        }
    }

    [Test]
    public void WithoutWikiAndAllowedHostsNoDocumentIsInternal()
    {
        var instructions = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, wiki: null, documentAccess: DocumentAccess.ONLY_CONFIGURED_SERVICES);
        Assert.That(instructions, Does.Contain("cannot be read"), "The model must not spend its calls on documents which are refused anyway.");
    }

    [TestCase(null, AttachedDocuments.ALL_DOCUMENTS)]
    [TestCase("", AttachedDocuments.ALL_DOCUMENTS)]
    [TestCase("ONLY_PUBLIC_DOCUMENTS", AttachedDocuments.ONLY_PUBLIC_DOCUMENTS)]
    [TestCase("OFF", AttachedDocuments.OFF)]
    [TestCase("EVERYTHING", AttachedDocuments.OFF)]
    [TestCase("2", AttachedDocuments.OFF)]
    public void AValueWhichNamesNoChoiceAttachesNoDocument(string? configuredValue, AttachedDocuments expected)
    {
        Assert.That(ReadWebPageTool.ReadAttachedDocuments(configuredValue), Is.EqualTo(expected), "A guess too loose would copy internal documents into the folders of chats.");
    }

    [TestCase(AttachedDocuments.ALL_DOCUMENTS, true, true)]
    [TestCase(AttachedDocuments.ALL_DOCUMENTS, false, true)]
    [TestCase(AttachedDocuments.ONLY_PUBLIC_DOCUMENTS, true, false)]
    [TestCase(AttachedDocuments.ONLY_PUBLIC_DOCUMENTS, false, true)]
    [TestCase(AttachedDocuments.OFF, true, false)]
    [TestCase(AttachedDocuments.OFF, false, false)]
    public void TheSettingDecidesWhichDocumentsAreAttached(AttachedDocuments attachedDocuments, bool isInternal, bool expected)
    {
        Assert.That(ReadWebPageTool.MayAttachDocument(attachedDocuments, isInternal), Is.EqualTo(expected));
    }

    [Test]
    public void TheOptionsOfAttachingNameEveryChoice()
    {
        var options = ToolSettingsOptionSources.Resolve(ToolSettingsOptionSources.ATTACHED_DOCUMENTS);
        Assert.That(options.Select(option => option.Value), Is.EquivalentTo(Enum.GetNames<AttachedDocuments>()));
    }

    [Test]
    public void TheInstructionsSayWhenADocumentStaysInTheChat()
    {
        var attaching = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.UNRESTRICTED, attachesDocuments: true);
        var notAttaching = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.UNRESTRICTED);
        var withoutDocuments = ReadWebPageTool.BuildSystemPromptInstructions(FreeAddressChoice.OFF, OutboundDataRestriction.UNRESTRICTED, WIKI, documentAccess: DocumentAccess.OFF, attachesDocuments: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(attaching, Does.Contain("attaches it to the latest message of the user"));
            Assert.That(notAttaching, Does.Contain("A long page or document returns only its beginning").And.Not.Contain("attaches"));
            Assert.That(withoutDocuments, Does.Not.Contain("attaches"), "Where no document can be read, none can stay in the chat either.");
        }
    }

    [TestCase("documentAccess", "EVERYTHING")]
    [TestCase("attachDocuments", "EVERYTHING")]
    [TestCase("maxDocumentMegabytes", "500")]
    [TestCase("maxDocumentMegabytes", "0")]
    public async Task AnInvalidDocumentSettingIsReported(string fieldName, string value)
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);
        var state = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string> { [fieldName] = value });

        Assert.That(state?.IsConfigured, Is.False);
    }

    [TestCase("documentAccess", "UNRESTRICTED")]
    [TestCase("documentAccess", "ONLY_LINKS_FROM_CHAT")]
    [TestCase("attachDocuments", "ONLY_PUBLIC_DOCUMENTS")]
    [TestCase("attachDocuments", "OFF")]
    [TestCase("maxDocumentMegabytes", "200")]
    public async Task AValidDocumentSettingIsAccepted(string fieldName, string value)
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);
        var state = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string> { [fieldName] = value });

        Assert.That(state, Is.Null);
    }
}