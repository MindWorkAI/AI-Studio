using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools;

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
    private TestDataSourceDialog dialog = null!;

    [SetUp]
    public void CreateSettings()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.dialog = new TestDataSourceDialog();
    }

    [Test]
    public void AnExportWhoseSourceIsKnownFillsTheTemplate()
    {
        var filling = DocumentExportFilling.Of(SOURCE, this.dialog.Service, this.settingsManager);

        Assert.That(filling?.Source, Is.EqualTo(SOURCE));
    }

    [Test]
    public void AnExportWhoseSourceNobodyKnowsSendsTheContentNowhere()
    {
        Assert.That(DocumentExportFilling.Of(null, this.dialog.Service, this.settingsManager), Is.Null);
    }

    [Test]
    public void TheSettingsSwitchFillingOff()
    {
        this.settingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled = false;

        Assert.That(DocumentExportFilling.Of(SOURCE, this.dialog.Service, this.settingsManager), Is.Null);
    }
}