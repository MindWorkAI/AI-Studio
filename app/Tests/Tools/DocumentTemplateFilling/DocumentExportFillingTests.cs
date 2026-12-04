using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Security;
using AIStudio.Tools.Word;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks when an export into a Word template lets the AI task fill it, and when it writes the content in place of the
/// sample text instead.
/// </summary>
[TestFixture]
public sealed class DocumentExportFillingTests
{
    private static readonly DocumentExportSource SOURCE = new("A chat", ChatRestrictions.NONE, null);

    private SettingsManager settingsManager = null!;
    private PromptInjectionGuardService guardService = null!;
    private DocumentTemplateFillingService fillingService = null!;

    [SetUp]
    public void CreateServices()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        // Choosing whether to fill needs neither the runtime nor a model:
        this.guardService = new PromptInjectionGuardService(null!, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        this.fillingService = new DocumentTemplateFillingService(this.settingsManager, null!, null!, null!, this.guardService, NullLogger<DocumentTemplateFillingService>.Instance);
    }

    [Test]
    public void AnExportWhoseSourceIsKnownFillsTheTemplate()
    {
        var filling = DocumentExportFilling.Of(SOURCE, this.fillingService, this.guardService, this.settingsManager);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filling?.Source, Is.EqualTo(SOURCE));
            Assert.That(filling?.FillingService, Is.SameAs(this.fillingService), "The export carries the services itself, since it outlives the component which started it.");
            Assert.That(filling?.GuardService, Is.SameAs(this.guardService));
        }
    }

    [Test]
    public void AnExportWhoseSourceNobodyKnowsSendsTheContentNowhere()
    {
        Assert.That(DocumentExportFilling.Of(null, this.fillingService, this.guardService, this.settingsManager), Is.Null);
    }

    [Test]
    public void TheSettingsSwitchFillingOff()
    {
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled = false;

        Assert.That(DocumentExportFilling.Of(SOURCE, this.fillingService, this.guardService, this.settingsManager), Is.Null);
    }

    [Test]
    public async Task AnErrorWhilePreparingIsNoUsableAnswer()
    {
        // Without the service which analyzes templates, preparing fails, as any error would, e.g., of a provider:
        await using var scope = this.guardService.BeginAction();
        var preparation = await this.fillingService.PrepareAsync("Letter ä ß € é ø ş ł ж 日本 한.docx", WordContent.Of("Text."), SOURCE, scope, null, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preparation.Filling, Is.Null);
            Assert.That(preparation.Issue, Is.EqualTo(DocumentTemplateFillingIssue.NO_USABLE_ANSWER), "Every export writes the content in place of the sample text then, also each file of a batch run.");
        }
    }

    [Test]
    public void ACanceledPreparationStaysCanceled()
    {
        var canceled = new CancellationToken(true);

        Assert.That(async () =>
        {
            await using var scope = this.guardService.BeginAction();
            await this.fillingService.PrepareAsync("Letter.docx", WordContent.Of("Text."), SOURCE, scope, null, canceled);
        }, Throws.InstanceOf<OperationCanceledException>());
    }
}