using AIStudio.Dialogs;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

using MudBlazor;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what work in the background asks about when it uses only some tools of a collection.
/// </summary>
/// <remarks>
/// A role of the agent team may mark and move mails, but never delete any. Asked for as a collection, changing mailboxes
/// holds a tool which confirms every single call, so the user would read that the work cannot run.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolRunConsentForToolsTests : ToolRegistryTestBase
{
    private static readonly ToolRunConsentOptions OPTIONS = new() { MayRunWithoutTools = false };

    private static readonly string[] CHANGES_WITHOUT_DELETING = [ToolSelectionRules.MARK_MAILS_TOOL_ID, ToolSelectionRules.MOVE_MAILS_TOOL_ID, ToolSelectionRules.CREATE_MAIL_FOLDER_TOOL_ID];

    [SetUp]
    public void SwitchThePreviewsOn()
    {
        var enabledPreviewFeatures = this.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures;
        enabledPreviewFeatures.Add(PreviewFeatures.PRE_RAG_2024);
        enabledPreviewFeatures.Add(PreviewFeatures.PRE_MAILBOXES_2026);
    }

    [Test]
    public async Task OnlyTheNamedToolsDecideWhetherTheWorkCanRun()
    {
        var registry = this.CreateRegistryOfTheApp();
        var dialog = new TestDataSourceDialog();
        dialog.Complete(DialogResult.Ok(ToolRunConsentOutcome.ALLOWED));

        var consent = await new ToolRunConsentService(registry, this.SettingsManager, MessageBus.INSTANCE).AskForToolsAsync(dialog.Service, CHANGES_WITHOUT_DELETING, OPTIONS);

        var shown = (IReadOnlyList<ToolCatalogItem>)dialog.Parameters![nameof(ToolRunConsentDialog.Tools)]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(consent.Outcome, Is.EqualTo(ToolRunConsentOutcome.ALLOWED));
            Assert.That(consent.ApprovedCollectionIds, Is.EquivalentTo(new[] { ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID }));
            Assert.That(shown.Single().Tools.Select(tool => tool.Definition.Id), Is.EqualTo(CHANGES_WITHOUT_DELETING), "The dialog knows which tools the consent is about.");
        }
    }

    [Test]
    public async Task TheWholeCollectionStillCannotRun()
    {
        var registry = this.CreateRegistryOfTheApp();
        var dialog = new TestDataSourceDialog();

        var consent = await new ToolRunConsentService(registry, this.SettingsManager, MessageBus.INSTANCE).AskAsync(dialog.Service, [ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID], OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(consent.MayStart, Is.False, "Deleting mails asks for every single call, which nobody could answer.");
            Assert.That(dialog.ShowCount, Is.Zero);
        }
    }

    [Test]
    public async Task NobodyIsAskedAboutAControlTool()
    {
        this.SettingsManager.ConfigurationData.Tools.ToolApprovalMode = ToolApprovalMode.ASK_FOR_EVERY_TOOL;
        var registry = this.CreateRegistry(new TestTool(Definition(activation: ToolActivation.HARNESS)) { OutboundData = ToolOutboundData.NONE });
        var dialog = new TestDataSourceDialog();

        var consent = await new ToolRunConsentService(registry, this.SettingsManager, MessageBus.INSTANCE).AskForToolsAsync(dialog.Service, [TOOL_ID], OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(consent.Outcome, Is.EqualTo(ToolRunConsentOutcome.NOT_NEEDED));
            Assert.That(dialog.ShowCount, Is.Zero);
        }
    }

    private ToolRegistry CreateRegistryOfTheApp() => this.CreateRegistry([new CodeToolSource(ToolsOfTheApp.CreateTools(this.SettingsManager, this.CreateToolSettingsService()), ToolsOfTheApp.CreateCollections())]);
}