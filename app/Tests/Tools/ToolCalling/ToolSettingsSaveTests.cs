using System.Security.Cryptography;

using AIStudio.Tools;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what saving the settings of a tool reports when the keyring of the operating system refuses a secret.
/// </summary>
/// <remarks>
/// The settings dialog used to close as if everything had been saved, while the API key the user
/// typed never reached the keyring, or the one they cleared stayed in it. FakeRuntime keeps no
/// keyring and refuses both, which stands for a keyring whose collection is locked.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSettingsSaveTests : ToolRegistryTestBase
{
    private const string API_KEY = "apiKey";
    private const string ADDRESS = "https://search.example.org";

    [TestCase("test-key_AbC-123.xyz", TestName = "A key the keyring does not store")]
    [TestCase("", TestName = "A cleared key the keyring does not remove")]
    public async Task AKeyringWhichRefusesASecretIsReported(string apiKey)
    {
        using var runtime = new FakeRuntime("unused");
        using var rustService = new RustService(runtime);
        rustService.SetLogger(NullLogger<RustService>.Instance);

        var encryption = new Encryption(NullLogger<Encryption>.Instance, RandomNumberGenerator.GetBytes(512), RandomNumberGenerator.GetBytes(16));
        await encryption.Initialize();
        rustService.SetEncryptor(encryption);

        var service = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);
        var result = await service.SaveSettingsAsync(DefinitionWithKey(), new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS, [API_KEY] = apiKey });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSaved, Is.False, "The dialog would close as if the key were saved.");
            Assert.That(result.FieldName, Is.EqualTo(API_KEY), "The dialog names the field.");
            Assert.That(result.Issue, Is.Not.Empty, "The user learns why.");
            Assert.That(this.SettingsManager.ConfigurationData.Tools.Settings[TOOL_ID][REQUIRED_SETTING], Is.EqualTo(ADDRESS), "The other settings are saved all the same.");
        }
    }

    [Test]
    public async Task SettingsWithoutSecretsAreSavedWithoutIssue()
    {
        var result = await this.CreateToolSettingsService().SaveSettingsAsync(Definition(requiresSetting: true), new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS });
        Assert.That(result, Is.EqualTo(ToolSettingsSaveResult.NONE));
    }

    /// <summary>
    /// A tool which needs an address and may use an API key.
    /// </summary>
    private static ToolDefinition DefinitionWithKey() => Definition() with
    {
        SettingsSchema = ToolSettingsSchemaBuilder.Create().Required(REQUIRED_SETTING).OptionalAPIKey(API_KEY).Build(),
    };
}