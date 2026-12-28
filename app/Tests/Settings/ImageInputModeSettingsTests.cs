using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Lua;
using Lua.Standard;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks the setting which decides how the AI gets images, and how an organization sets it through a configuration plugin.
/// </summary>
/// <remarks>
/// The settings are reached through Program.SERVICE_PROVIDER, as in the app, because a managed setting writes its value
/// and its lock there.
/// </remarks>
[TestFixture]
public sealed class ImageInputModeSettingsTests
{
    private static readonly Guid PLUGIN_ID = Guid.Parse("5b0d3c1e-7a42-4f6b-9c58-1e2f7d90a6c4");

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void CreateSettings()
    {
        // Creating the settings data registers every managed setting:
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // The managed state of a setting outlives this fixture, so we release what the plugin took over:
        ManagedConfiguration.CleanupLeftOverManagedConfigurations([], new HashSet<Guid>());

        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [Test]
    public void NewSettingsLetAModelDescribeImages()
    {
        Assert.That(new DataApp().ImageInputMode, Is.EqualTo(ImageInputMode.DESCRIBE), "Nobody should have to know about this setting to be protected.");
    }

    [Test]
    public void TheSettingsOfferEveryMode()
    {
        var modes = ConfigurationSelectDataFactory.GetImageInputModeData().Select(data => data.Value);

        Assert.That(modes, Is.EquivalentTo(Enum.GetValues<ImageInputMode>()));
    }

    [TestCase("DESCRIBE", ImageInputMode.DESCRIBE)]
    [TestCase("DISABLED", ImageInputMode.DISABLED)]
    [TestCase("NATIVE", ImageInputMode.NATIVE)]
    public async Task APluginSetsAndLocksTheMode(string configuredMode, ImageInputMode expectedMode)
    {
        var processed = await ProcessAsync(configuredMode);

        ManagedConfiguration.TryGet(x => x.App, x => x.ImageInputMode, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.App.ImageInputMode, Is.EqualTo(expectedMode));
            Assert.That(configMeta.IsLocked, Is.True);
        }
    }

    [Test]
    public async Task AMisspelledModeKeepsImagesFromTheAI()
    {
        var processed = await ProcessAsync("NATIV");

        ManagedConfiguration.TryGet(x => x.App, x => x.ImageInputMode, out var configMeta);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(processed, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.App.ImageInputMode, Is.EqualTo(ImageInputMode.DISABLED), "Nobody knows which mode the organization meant, so the strictest one applies.");
            Assert.That(configMeta.IsLocked, Is.True);
        }
    }

    /// <summary>
    /// Lets a configuration plugin set how the AI gets images.
    /// </summary>
    /// <param name="mode">The name of the mode as the plugin writes it.</param>
    /// <returns>Whether the plugin's value was taken.</returns>
    private static async Task<bool> ProcessAsync(string mode)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();

        await state.DoStringAsync($"""
                                   SETTINGS = {"{}"}
                                   SETTINGS["DataApp.ImageInputMode"] = "{mode}"
                                   """);

        if (!state.Environment["SETTINGS"].TryRead<LuaTable>(out var settingsTable))
            throw new InvalidOperationException("The settings of this test are not a Lua table.");

        return ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ImageInputMode, PLUGIN_ID, settingsTable, false);
    }
}