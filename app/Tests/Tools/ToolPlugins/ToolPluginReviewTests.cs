using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks what the plugin page and the consent dialog offer for a tool plugin: the position of its switch, and what the user can do about it.
/// </summary>
/// <remarks>
/// Both only show what these types decide. Which plugins an organization enforces is static state of the
/// plugin factory, and the settings are reached through Program.SERVICE_PROVIDER, which is why this
/// fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolPluginReviewTests : PluginToolTestBase
{
    [TearDown]
    public void ForgetActivations() => PluginFactory.RefreshToolPluginActivations([]);

    #region The switch on the plugin page

    [Test]
    public async Task APluginWhichDoesNotRunHasALockedSwitch()
    {
        await this.CreateRegistryAsync();

        var activationSwitch = ToolPluginSwitch.Of(Guid.Parse(ToolPluginSample.ID), this.TrustService);

        AssertSwitch(activationSwitch, isOn: false, isLocked: true, showsPluginFirst: false, "not running");
    }

    [Test]
    public async Task ANewPluginAsksForTheConsentFirst()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));

        AssertSwitch(this.SwitchOf(plugin), isOn: false, isLocked: false, showsPluginFirst: true, "needs your consent");
    }

    [Test]
    public async Task AChangedPluginIsOffUntilTheUserConsentsAgain()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: "-- Changed.");
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        await this.TrustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        var switchBefore = this.SwitchOf(plugin);

        await this.CreateRegistryAsync(new ToolPluginCandidate(changedPlugin, INSTALLED_BY_USER));

        AssertSwitch(switchBefore, isOn: true, isLocked: false, showsPluginFirst: false, "Disable plugin");
        AssertSwitch(this.SwitchOf(changedPlugin), isOn: false, isLocked: false, showsPluginFirst: true, "consent again");
    }

    [Test]
    public async Task APluginOfTheOrganizationIsShownOnce()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, DEPLOYED));
        var switchBefore = this.SwitchOf(plugin);

        await this.TrustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        await this.TrustService.DisableAsync(plugin.Id);

        AssertSwitch(switchBefore, isOn: false, isLocked: false, showsPluginFirst: true, "Enable plugin");
        AssertSwitch(this.SwitchOf(plugin), isOn: false, isLocked: false, showsPluginFirst: false, "Enable plugin");
    }

    [Test]
    public async Task ABlockedPluginSaysWhy()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.SettingsManager.ConfigurationData.ToolPlugins.AllowUserInstalledToolPlugins = false;
        this.SwitchOn(plugin);

        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));

        AssertSwitch(this.SwitchOf(plugin), isOn: false, isLocked: true, showsPluginFirst: false, "only allows approved tool plugins");
    }

    [Test]
    public async Task APluginTheOrganizationRequiresCannotBeSwitchedOff()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var candidate = new ToolPluginCandidate(plugin, DEPLOYED);
        this.SettingsManager.ConfigurationData.ToolPlugins.ApprovedToolPlugins.Add(new() { PluginHash = plugin.Snapshot.Hash, Activate = true });
        await this.CreateRegistryAsync(candidate);
        PluginFactory.RefreshToolPluginActivations([candidate]);

        AssertSwitch(this.SwitchOf(plugin), isOn: true, isLocked: true, showsPluginFirst: false, "requires this plugin to stay enabled");
    }

    #endregion

    #region The consent dialog

    [Test]
    public async Task ANewPluginCanBeConsentedTo()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        var review = this.ReviewOf(plugin);

        await this.TrustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        var reviewAfterConsent = review.Update(this.TrustService);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(review.Action, Is.EqualTo(ToolPluginReviewAction.CONSENT));
            Assert.That(review.Changes, Is.Empty, "There is no earlier version to compare it with.");
            Assert.That(review.Trust.Describe(), Does.Contain("only after you allowed it"));
            Assert.That(reviewAfterConsent.Action, Is.EqualTo(ToolPluginReviewAction.NONE), "The plugin works already.");
            Assert.That(reviewAfterConsent.Trust.Describe(), Does.Contain("You allowed this version"));
        }
    }

    [Test]
    public async Task AChangedPluginShowsWhatIsDifferent()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: "COLLECTIONS.glossary.DataSecurity = 'ALLOW_ANY'");
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        await this.TrustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        await this.CreateRegistryAsync(new ToolPluginCandidate(changedPlugin, INSTALLED_BY_USER));

        var review = this.ReviewOf(changedPlugin);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(review.Action, Is.EqualTo(ToolPluginReviewAction.CONSENT));
            Assert.That(review.Changes.Select(change => change.Area), Is.EqualTo(new[] { ToolPluginChangeArea.COLLECTION, ToolPluginChangeArea.FILE }));
            Assert.That(review.Trust.Describe(), Does.Contain("changed since you allowed it"));
        }
    }

    [Test]
    public async Task ANewVersionOfTheOrganizationShowsNoChanges()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var newVersion = await ToolPluginSample.LoadAsync(changes: "-- A new version.");
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        await this.TrustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        // The department hands out the plugin from now on, and the user switched it off before:
        await this.TrustService.DisableAsync(plugin.Id);
        await this.CreateRegistryAsync(new ToolPluginCandidate(newVersion, DEPLOYED));
        var review = this.ReviewOf(newVersion);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(review.Action, Is.EqualTo(ToolPluginReviewAction.ENABLE));
            Assert.That(review.Changes, Is.Empty, "The organization vouches for it, so there is nothing to consent to again.");
            Assert.That(review.Trust.Describe(), Does.Contain("Your organization provides this plugin"));
        }
    }

    [Test]
    public async Task ABlockedPluginOffersNothing()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.SettingsManager.ConfigurationData.ToolPlugins.AllowUserInstalledToolPlugins = false;
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));

        Assert.That(this.ReviewOf(plugin).Action, Is.EqualTo(ToolPluginReviewAction.NONE));
    }

    [Test]
    public async Task TheDialogKeepsTheVersionTheUserReads()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: "-- Changed while the user was reading.");
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        var review = this.ReviewOf(plugin);

        await this.CreateRegistryAsync(new ToolPluginCandidate(changedPlugin, INSTALLED_BY_USER));
        var updatedReview = review.Update(this.TrustService);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(review.IsOutdated, Is.False);
            Assert.That(updatedReview.IsOutdated, Is.True);
            Assert.That(updatedReview.Action, Is.EqualTo(ToolPluginReviewAction.NONE), "Nobody read the version which runs now.");
            Assert.That(updatedReview.Plugin, Is.SameAs(plugin));
        }
    }

    [Test]
    public async Task WithoutThePreviewThereIsNothingToSee()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        var review = this.ReviewOf(plugin);

        this.SwitchPreview(on: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolPluginReview.Of(plugin.Id, this.TrustService, this.TextFilter), Is.Null);
            Assert.That(review.Update(this.TrustService).IsOutdated, Is.True, "A dialog which is open already takes no consent anymore.");
        }
    }

    [Test]
    public async Task APluginWhoseTextsWereNotCheckedYetIsNotShown()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.TrustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);

        Assert.That(ToolPluginReview.Of(plugin.Id, this.TrustService, this.TextFilter), Is.Null, "The user has to read what the model reads.");
    }

    [Test]
    public async Task TheUserReadsWhatTheModelReads()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: $$"""
            COLLECTIONS.glossary.SystemPrompt = "Be brief. {{PASSAGE}}"
            TOOLS.look_up.Parameters.properties.term.description = "Größe & <Maß> 日本. {{PASSAGE}}"
            """);
        await this.CreateRegistryAsync(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));

        var texts = this.ReviewOf(plugin).Texts;
        var schema = texts.Manifest.Tools.Single().Parameters.ToReadableJson();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts.ChangedNames, Is.EqualTo(new[] { "Glossary", "Look up a term" }));
            Assert.That(texts.Manifest.Collections.Single().SystemPrompt, Is.EqualTo($"Be brief. {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(schema, Does.Contain($"\"description\": \"Größe & <Maß> 日本. {FakeRuntime.REDACTION_MARKER}\"").And.Not.Contain(PASSAGE), "No character shows up as a code.");
            Assert.That(schema, Does.StartWith("{\n  \"").And.Not.Contain('\r'));
        }
    }

    #endregion

    private ToolPluginSwitch SwitchOf(PluginTools plugin) => ToolPluginSwitch.Of(plugin.Id, this.TrustService);

    private ToolPluginReview ReviewOf(PluginTools plugin)
    {
        var review = ToolPluginReview.Of(plugin.Id, this.TrustService, this.TextFilter);
        Assert.That(review, Is.Not.Null, "The plugin runs, and its texts were checked.");
        return review!;
    }

    private static void AssertSwitch(ToolPluginSwitch activationSwitch, bool isOn, bool isLocked, bool showsPluginFirst, string tooltip)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(activationSwitch.IsOn, Is.EqualTo(isOn), "On");
            Assert.That(activationSwitch.IsLocked, Is.EqualTo(isLocked), "Locked");
            Assert.That(activationSwitch.ShowsPluginFirst, Is.EqualTo(showsPluginFirst), "Shows the plugin first");
            Assert.That(activationSwitch.Tooltip, Does.Contain(tooltip));
        }
    }
}