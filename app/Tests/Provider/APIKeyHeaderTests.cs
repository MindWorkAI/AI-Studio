using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.Google;
using AIStudio.Provider.Helmholtz;
using AIStudio.Provider.OpenAI;
using AIStudio.Provider.SelfHosted;
using AIStudio.Settings;
using AIStudio.Tests.Tools;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that no API key reaches a header which the header cannot carry.
/// </summary>
/// <remarks>
/// <para>
/// .NET refuses such a key only while sending, with a message nobody understands, and two of its
/// messages about line breaks even quote the key. A provider therefore never decrypts a stored key
/// on its own: BaseProvider checks every key before it goes into a header, and the providers which
/// load their models on their own ways check the key they get from there.
/// </para>
/// <para>
/// Headers.Add parses an Authorization header and quotes the whole value in its exception when it
/// cannot, e.g., for a bare key with a '/'. A provider therefore sets this header through
/// AuthenticationHeaderValue or, for a bare key, through TryAddWithoutValidation.
/// </para>
/// <para>
/// The models are loaded with a key the user is entering, which needs neither the keyring nor the
/// network: a key which cannot be sent is refused before any request. Building a provider reads the
/// settings, so they are reached through Program.SERVICE_PROVIDER, as in the app.
/// </para>
/// <para>
/// An embedding request takes a key the user is entering as well, when a dialog compares an
/// embedding provider with a stored index before the user saved it. That key goes through the same
/// check as a stored one, so it is encrypted first, as the keyring would hand it over.
/// </para>
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed partial class APIKeyHeaderTests
{
    private static readonly string ZERO_WIDTH_SPACE = ((char)0x200B).ToString();

    /// <summary>
    /// A key as Fireworks issues them, which its transcription gets without the scheme 'Bearer'.
    /// </summary>
    private const string BARE_KEY = "fw_3ZAbC123xyz";

    private static readonly AIStudio.Provider.Model EMBEDDING_MODEL = new("embedding-small", "embedding-small");

    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettings()
    {
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(new SettingsManager(NullLogger<SettingsManager>.Instance, null!)).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [Test]
    public void OnlyBaseProviderDecryptsAKeyForAHeader()
    {
        var providerDirectory = Path.Combine(AppSourceDirectory(), "Provider");
        var decryptions = Directory.EnumerateFiles(providerDirectory, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path.GetRelativePath(providerDirectory, path), DecryptionRegex().Count(File.ReadAllText(path))))
            .Where(file => file.Item2 > 0)
            .ToDictionary(file => file.Item1, file => file.Item2);

        Assert.That(decryptions, Is.EqualTo(new Dictionary<string, int> { ["BaseProvider.cs"] = 2 }), "A stored key goes into a header through DecryptAPIKey only; GetModelLoadingSecretKey is the other place which may decrypt one.");
    }

    [Test]
    public void NoProviderParsesAKeyAsAnAuthorizationHeader()
    {
        var providerDirectory = Path.Combine(AppSourceDirectory(), "Provider");
        var files = Directory.EnumerateFiles(providerDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => ValidatedAuthorizationRegex().IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(providerDirectory, path));

        Assert.That(files, Is.Empty, "Headers.Add quotes an Authorization header it cannot parse, i.e., the key, in its exception; use AuthenticationHeaderValue, or TryAddWithoutValidation for a bare key.");
    }

    [Test]
    public void ABareKeyGoesOutAsBefore()
    {
        using var validated = new HttpRequestMessage();
        validated.Headers.Add("Authorization", BARE_KEY);

        using var unvalidated = new HttpRequestMessage();
        unvalidated.Headers.TryAddWithoutValidation("Authorization", BARE_KEY);

        Assert.That(unvalidated.Headers.ToString(), Is.EqualTo(validated.Headers.ToString()));
    }

    private static IEnumerable<TestCaseData> ProvidersWhichLoadModels()
    {
        yield return new TestCaseData(() => new ProviderOpenAI()).SetArgDisplayNames("OpenAI");
        yield return new TestCaseData(() => new ProviderAnthropic()).SetArgDisplayNames("Anthropic");
        yield return new TestCaseData(() => new ProviderHelmholtz()).SetArgDisplayNames("Helmholtz");
        yield return new TestCaseData(() => new ProviderSelfHosted(Host.OLLAMA, "http://localhost:11434")).SetArgDisplayNames("Ollama");
        yield return new TestCaseData(() => new ProviderSelfHosted(Host.LLAMA_CPP, "http://localhost:8080")).SetArgDisplayNames("llama.cpp");
    }

    [TestCaseSource(nameof(ProvidersWhichLoadModels))]
    public async Task AKeyWhichCannotBeSentLoadsNoModels(Func<BaseProvider> createProvider)
    {
        var provider = createProvider();
        var result = await provider.GetTextModels($"sk-proj{ZERO_WIDTH_SPACE}AbC123");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.FailureReason, Is.EqualTo(ModelLoadFailureReason.INVALID_API_KEY_CHARACTERS));
            Assert.That(result.Models, Is.Empty, "A model which the provider did not report itself may be retired there, so none is offered on our own account.");
        }
    }

    private static IEnumerable<TestCaseData> ProvidersWhichEmbed()
    {
        yield return new TestCaseData(() => new ProviderOpenAI()).SetArgDisplayNames("OpenAI");
        yield return new TestCaseData(() => new ProviderGoogle()).SetArgDisplayNames("Google");
        yield return new TestCaseData(() => new ProviderSelfHosted(Host.VLLM, "http://localhost:8000")).SetArgDisplayNames("vLLM");
    }

    [TestCaseSource(nameof(ProvidersWhichEmbed))]
    public async Task AKeyBeingEnteredWhichCannotBeSentEmbedsNothing(Func<BaseProvider> createProvider)
    {
        var previousEncryption = Program.ENCRYPTION;
        Program.ENCRYPTION = await EncryptionTests.CreateEncryptionAsync();
        try
        {
            var provider = createProvider();
            var settingsManager = this.serviceProvider.GetRequiredService<SettingsManager>();
            var exception = await Assert.ThrowsAsync<ProviderRequestException>(() => provider.EmbedTextAsync(EMBEDDING_MODEL, settingsManager, $"sk-proj{ZERO_WIDTH_SPACE}AbC123", CancellationToken.None, "A text"));

            Assert.That(exception?.FailureReason, Is.EqualTo(ProviderRequestFailureReason.INVALID_API_KEY_CHARACTERS), "A key the user is entering is checked like a stored one, before any request.");
        }
        finally
        {
            Program.ENCRYPTION = previousEncryption;
        }
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task AnEmptyKeyBeingEnteredIsNoKey(string apiKeyProvisional)
    {
        var settingsManager = this.serviceProvider.GetRequiredService<SettingsManager>();
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(() => new ProviderOpenAI().EmbedTextAsync(EMBEDDING_MODEL, settingsManager, apiKeyProvisional, CancellationToken.None, "A text"));

        Assert.That(exception?.FailureReason, Is.EqualTo(ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY));
    }

    [Test]
    public void TheUserLearnsWhatToDo()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ModelLoadFailureReason.INVALID_API_KEY_CHARACTERS.ToUserMessage("My provider"), Does.Contain("My provider"));
            Assert.That(ProviderRequestFailureReason.INVALID_API_KEY_CHARACTERS.Name, Is.Not.Empty);
            Assert.That(ProviderRequestFailureReason.INVALID_API_KEY_CHARACTERS.IsFixedInProviderSettings, Is.True);
        }
    }

    [GeneratedRegex(@"\.Decrypt\(Program\.ENCRYPTION\)")]
    private static partial Regex DecryptionRegex();

    [GeneratedRegex(@"\.Headers\.Add\(\s*""Authorization""")]
    private static partial Regex ValidatedAuthorizationRegex();

    private static string AppSourceDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "MindWork AI Studio"));
}