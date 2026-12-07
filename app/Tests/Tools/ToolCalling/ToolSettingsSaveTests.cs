using System.Security.Cryptography;

using AIStudio.Tools;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what saving the settings of a tool reports when the keyring of the operating system refuses a secret, and which secrets it writes at all.
/// </summary>
/// <remarks>
/// The settings dialog used to close as if everything had been saved, while the API key the user
/// typed never reached the keyring, or the one they cleared stayed in it. FakeRuntime keeps no
/// keyring and refuses both, which stands for a keyring whose collection is locked.<br/><br/>
/// The dialog also used to remove an API key the keyring could not read when it opened: the field
/// looked empty, and saving it empty removed the key.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolSettingsSaveTests : ToolRegistryTestBase
{
    private const string API_KEY = "apiKey";
    private const string ADDRESS = "https://search.example.org";
    private const string TEST_KEY = "test-key_AbC-123.xyz";

    [TestCase(TEST_KEY, TestName = "A key the keyring does not store")]
    [TestCase("", TestName = "A cleared key the keyring does not remove")]
    public async Task AKeyringWhichRefusesASecretIsReported(string apiKey)
    {
        using var runtime = new FakeRuntime("unused");
        using var rustService = await CreateRustService(runtime);

        var service = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);
        var result = await service.SaveSettingsAsync(DefinitionWithKey(), new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS, [API_KEY] = apiKey });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(runtime.ChangedSecrets, Is.EqualTo(new[] { $"tool::{TOOL_ID}::{API_KEY}" }), "The key was sent to the keyring.");
            Assert.That(result.IsSaved, Is.False, "The dialog would close as if the key were saved.");
            Assert.That(result.FieldName, Is.EqualTo(API_KEY), "The dialog names the field.");
            Assert.That(result.Issue, Is.Not.Empty, "The user learns why.");
            Assert.That(this.SettingsManager.ConfigurationData.Tools.Settings[TOOL_ID][REQUIRED_SETTING], Is.EqualTo(ADDRESS), "The other settings are saved all the same.");
        }
    }

    [Test]
    public async Task ASecretWhichIsNotSentStaysInTheKeyring()
    {
        using var runtime = new FakeRuntime("unused");
        using var rustService = await CreateRustService(runtime);

        var service = new ToolSettingsService(this.SettingsManager, rustService, NullLogger<ToolSettingsService>.Instance);
        var result = await service.SaveSettingsAsync(DefinitionWithKey(), new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(runtime.ChangedSecrets, Is.Empty, "The keyring may hold a key the dialog could not read, which must not be removed.");
            Assert.That(result, Is.EqualTo(ToolSettingsSaveResult.NONE));
            Assert.That(this.SettingsManager.ConfigurationData.Tools.Settings[TOOL_ID][REQUIRED_SETTING], Is.EqualTo(ADDRESS), "The other settings are saved.");
        }
    }

    [TestCase(null, "", false, TestName = "A key the keyring could not read, left empty, stays as it is")]
    [TestCase(TEST_KEY, "", true, TestName = "A key which was read and then cleared is removed")]
    [TestCase(null, TEST_KEY, true, TestName = "A key typed into an empty field is stored")]
    [TestCase(TEST_KEY, TEST_KEY, false, TestName = "A key left as it was is not written again")]
    public void OnlyTheSecretsTheUserChangedAreSaved(string? loadedKey, string apiKey, bool isKeySaved)
    {
        var loadedValues = new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS };
        if (loadedKey is not null)
            loadedValues[API_KEY] = loadedKey;

        var values = new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS, [API_KEY] = apiKey };
        var valuesToSave = ToolSettingsService.LeaveOutUnchangedSecrets([DefinitionWithKey()], values, loadedValues);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(valuesToSave.ContainsKey(API_KEY), Is.EqualTo(isKeySaved));
            Assert.That(valuesToSave[REQUIRED_SETTING], Is.EqualTo(ADDRESS), "A field which is no secret is always saved, changed or not.");
        }
    }

    [Test]
    public async Task SettingsWithoutSecretsAreSavedWithoutIssue()
    {
        var result = await this.CreateToolSettingsService().SaveSettingsAsync(Definition(requiresSetting: true), new Dictionary<string, string> { [REQUIRED_SETTING] = ADDRESS });
        Assert.That(result, Is.EqualTo(ToolSettingsSaveResult.NONE));
    }

    /// <summary>
    /// A connection to the test runtime, which encrypts secrets as the app does before it sends them.
    /// </summary>
    private static async Task<RustService> CreateRustService(FakeRuntime runtime)
    {
        var rustService = new RustService(runtime);
        rustService.SetLogger(NullLogger<RustService>.Instance);

        var encryption = new Encryption(NullLogger<Encryption>.Instance, RandomNumberGenerator.GetBytes(512), RandomNumberGenerator.GetBytes(16));
        await encryption.Initialize();
        rustService.SetEncryptor(encryption);
        return rustService;
    }

    /// <summary>
    /// A tool which needs an address and may use an API key.
    /// </summary>
    private static ToolDefinition DefinitionWithKey() => Definition() with
    {
        SettingsSchema = ToolSettingsSchemaBuilder.Create().Required(REQUIRED_SETTING).OptionalAPIKey(API_KEY).Build(),
    };
}