using AIStudio.Models;
using AIStudio.Models.Live;
using AIStudio.Provider;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Services;

/// <summary>
/// Checks when AI Studio asks a provider for its models in the background.
/// </summary>
/// <remarks>
/// The answer to "is the window known?" comes from the shared ListedModels, so every test uses
/// provider IDs of its own and forgets what it reported afterwards.
/// </remarks>
[TestFixture]
public sealed class ModelListingServiceTests
{
    private const string A_MACHINE = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string ANOTHER_MACHINE = "aaaaaaaa-0000-0000-0000-000000000002";
    private const string MODEL = "Qwen/Qwen3.8-27B-FP8";

    /// <summary>
    /// A provider whose model list states windows.
    /// </summary>
    private const LLMProviders STATING_PROVIDER = LLMProviders.LITE_LLM;

    private ModelListingService service = null!;

    [SetUp]
    public void CreateService() => this.service = new(NullLogger<ModelListingService>.Instance, new ApplicationLifetime(NullLogger<ApplicationLifetime>.Instance));

    [TearDown]
    public void ForgetWhatTheMachinesSaid()
    {
        ListedModels.Shared.Report(A_MACHINE, []);
        ListedModels.Shared.Report(ANOTHER_MACHINE, []);
    }

    [Test]
    public void AModelNothingIsKnownAboutIsAskedFor()
    {
        Assert.That(this.service.ShouldAsk(STATING_PROVIDER, A_MACHINE, MODEL), Is.True);
    }

    [Test]
    public void AModelWhoseWindowIsKnownIsNotAskedFor()
    {
        ListedModels.Shared.Report(A_MACHINE, [new(MODEL, ContextWindow.Of(262_144))]);

        Assert.That(this.service.ShouldAsk(STATING_PROVIDER, A_MACHINE, MODEL), Is.False);
    }

    [Test]
    public void AMachineIsNotAskedAgainRightAway()
    {
        //
        // A provider which states no window for the configured model would otherwise be asked
        // again with every selection and every change of the configuration.
        //
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.service.ShouldAsk(STATING_PROVIDER, A_MACHINE, MODEL), Is.True);
            Assert.That(this.service.ShouldAsk(STATING_PROVIDER, A_MACHINE, MODEL), Is.False);
            Assert.That(this.service.ShouldAsk(STATING_PROVIDER, A_MACHINE, "another-model"), Is.False, "The machine was just asked for its whole list.");
            Assert.That(this.service.ShouldAsk(STATING_PROVIDER, ANOTHER_MACHINE, MODEL), Is.True, "Another machine was not asked yet.");
        }
    }

    [Test]
    public void AProviderWhoseWindowTheExpertSettingsSetIsNotAskedFor()
    {
        //
        // The expert settings win over what the list states, so loading it ahead of time would
        // change nothing anybody sees. A configuration plugin writes into the same place.
        //
        var configured = new AIStudio.Settings.Provider(0, A_MACHINE, "Test", STATING_PROVIDER, new Model(MODEL, null))
        {
            CapabilityOverrides = new() { ContextWindowTokens = 32_768 }
        };

        Assert.That(this.service.ShouldAsk(configured), Is.False);
    }

    [Test]
    public void AProviderWhoseExpertSettingsLeaveTheWindowOpenIsAskedFor()
    {
        var configured = new AIStudio.Settings.Provider(0, A_MACHINE, "Test", STATING_PROVIDER, new Model(MODEL, null))
        {
            CapabilityOverrides = new() { FunctionCalling = true }
        };

        Assert.That(this.service.ShouldAsk(configured), Is.True);
    }

    [TestCase(LLMProviders.OPEN_AI, TestName = "OpenAI, whose list states no window")]
    [TestCase(LLMProviders.GWDG, TestName = "GWDG, whose list states no window")]
    [TestCase(LLMProviders.NONE, TestName = "No provider at all")]
    public void AProviderWhoseListStatesNoWindowIsNotAskedFor(LLMProviders providerType)
    {
        Assert.That(this.service.ShouldAsk(providerType, A_MACHINE, MODEL), Is.False);
    }

    [TestCase("", MODEL, TestName = "A provider without an ID")]
    [TestCase(A_MACHINE, "", TestName = "A provider without a model")]
    [TestCase(A_MACHINE, "   ", TestName = "A provider with a blank model")]
    public void NothingToAskAboutIsNotAskedFor(string configuredProviderId, string modelId)
    {
        Assert.That(this.service.ShouldAsk(STATING_PROVIDER, configuredProviderId, modelId), Is.False);
    }
}