using System.Diagnostics.CodeAnalysis;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;

using Lua;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks which tool plugins may be used: who vouches for them, what blocks them, and what the
/// consent of the user covers.
/// </summary>
/// <remarks>
/// AI Studio registers no capability yet, so the tests bring two of their own: one without a policy,
/// and one whose policy refuses every permission. Which plugins an organization enforces is static
/// state of the plugin factory, which is why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolPluginTrustTests
{
    private const string OTHER_ID = "0c5e7a93-4d1b-4f86-9a2e-b8d3f6071c5a";
    private const string READ_PERMISSION = "hr_read = { Kind = 'DATABASE', Justification = 'Reads the employees.' }";
    private const string RUN_PERMISSION = "convert = { Kind = 'PROCESS', Justification = 'Converts files.' }";
    private const string POLICY_OBJECTION = "Programs may only run from a deployed plugin.";

    private const int INSTALLED_BY_USER = 0;
    private const int DEPLOYED = 1;
    private const int TEST_CONFIGURATION = 2;

    private SettingsManager settingsManager = null!;
    private ToolPluginCapabilities capabilities = null!;
    private ToolPluginTrustService trustService = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    private DataToolPlugins Rules => this.settingsManager.ConfigurationData.ToolPlugins;

    [SetUp]
    public void CreateTrustService()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_TOOL_PLUGINS_2026);
        this.capabilities = new ToolPluginCapabilities([new TestCapability("DATABASE", null), new TestCapability("PROCESS", POLICY_OBJECTION)]);
        this.trustService = new ToolPluginTrustService(this.settingsManager, this.capabilities, NullLogger<ToolPluginTrustService>.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(this.capabilities).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        // Without plugins, no activation of the organization is left:
        PluginFactory.RefreshToolPluginActivations([]);
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    #region Who vouches for a plugin

    [TestCase(DEPLOYED)]
    [TestCase(TEST_CONFIGURATION)]
    public async Task ADeployedPluginIsTrustedWhateverTheRulesForOthersSay(int authority)
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: $"{READ_PERMISSION}, {RUN_PERMISSION}");
        this.Rules.AllowUserInstalledToolPlugins = false;

        AssertTrust(this.Decide(new ToolPluginCandidate(plugin, authority)), ToolPluginTrustSource.ORGANIZATION_DEPLOYED, ToolPluginTrustStatus.TRUSTED);
    }

    [Test]
    public async Task AnApprovedPluginIsTrustedWhereverItLies()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: $"{READ_PERMISSION}, {RUN_PERMISSION}");
        this.Rules.AllowUserInstalledToolPlugins = false;

        // An organization may write the hash in lowercase and with white space around it:
        var approval = new DataToolPluginApproval { PluginHash = $" {plugin.Snapshot.Hash.ToLowerInvariant()} ", ApprovedBy = "IT" };
        this.Rules.ApprovedToolPlugins.Add(approval);

        var trust = this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER));
        AssertTrust(trust, ToolPluginTrustSource.ORGANIZATION_APPROVED, ToolPluginTrustStatus.TRUSTED);
        Assert.That(trust.Approval, Is.SameAs(approval));
    }

    [Test]
    public async Task AnApprovalCountsForExactlyOneVersion()
    {
        using var approvedPlugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: "-- Changed.");
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = approvedPlugin.Snapshot.Hash });

        AssertTrust(this.Decide(new ToolPluginCandidate(changedPlugin, INSTALLED_BY_USER)), ToolPluginTrustSource.USER_INSTALLED, ToolPluginTrustStatus.NEEDS_CONSENT);
    }

    [Test]
    public async Task AnApprovalWithoutAHashApprovesNothing()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = " " });

        AssertTrust(this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), ToolPluginTrustSource.USER_INSTALLED, ToolPluginTrustStatus.NEEDS_CONSENT);
    }

    [Test]
    public async Task WhatAPluginSaysAboutItsDeploymentIsNoProof()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: "DEPLOYED_USING_CONFIG_SERVER = true");

        AssertTrust(this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), ToolPluginTrustSource.USER_INSTALLED, ToolPluginTrustStatus.NEEDS_CONSENT);
    }

    #endregion

    #region What blocks a plugin

    [Test]
    public async Task AnOrganizationMayAllowApprovedPluginsOnly()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: RUN_PERMISSION);
        this.settingsManager.ConfigurationData.ToolPluginConsents = [ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow)];
        this.Rules.AllowUserInstalledToolPlugins = false;

        AssertBlocked(this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), new ToolPluginBlockReason(ToolPluginBlockReasonKind.ONLY_APPROVED_PLUGINS));
    }

    [Test]
    public async Task EveryPermissionWhichIsNotAllowedIsNamed()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: $"{READ_PERMISSION}, {RUN_PERMISSION}");

        AssertBlocked(this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), new ToolPluginBlockReason(ToolPluginBlockReasonKind.PERMISSION_KIND_NOT_ALLOWED, "convert", "PROCESS"), new ToolPluginBlockReason(ToolPluginBlockReasonKind.PERMISSION_KIND_NOT_ALLOWED, "hr_read", "DATABASE"));
    }

    [Test]
    public async Task ThePolicyOfAnAllowedKindStillCounts()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: $"{READ_PERMISSION}, {RUN_PERMISSION}");
        this.Rules.AllowedPermissionKindsForUserInstalled.UnionWith(["DATABASE", "PROCESS"]);

        AssertBlocked(this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), new ToolPluginBlockReason(ToolPluginBlockReasonKind.PERMISSION_AGAINST_POLICY, "convert", POLICY_OBJECTION));
    }

    [Test]
    public async Task AnAllowedPermissionStillNeedsTheConsent()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: READ_PERMISSION);
        this.Rules.AllowedPermissionKindsForUserInstalled.Add("DATABASE");

        AssertTrust(this.Decide(new ToolPluginCandidate(plugin, INSTALLED_BY_USER)), ToolPluginTrustSource.USER_INSTALLED, ToolPluginTrustStatus.NEEDS_CONSENT);
    }

    [TestCase(DEPLOYED, INSTALLED_BY_USER)]
    [TestCase(TEST_CONFIGURATION, DEPLOYED)]
    public async Task TheHigherAuthorityWinsANamespace(int higherAuthority, int lowerAuthority)
    {
        using var winner = await ToolPluginSample.LoadAsync(name: "Company glossary");
        using var loser = await ToolPluginSample.LoadAsync(OTHER_ID);

        // Neither an approval nor the consent helps the other plugin:
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = loser.Snapshot.Hash });
        this.settingsManager.ConfigurationData.ToolPluginConsents = [ToolPluginConsent.To(loser, DateTimeOffset.UtcNow)];
        this.trustService.SetPlugins([new ToolPluginCandidate(loser, lowerAuthority), new ToolPluginCandidate(winner, higherAuthority)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.TrustOf(winner).Status, Is.EqualTo(ToolPluginTrustStatus.TRUSTED));
            AssertBlocked(this.TrustOf(loser), new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_OF_ORGANIZATION, ToolPluginSample.NAMESPACE, "Company glossary"));
        }
    }

    [TestCase(DEPLOYED)]
    [TestCase(INSTALLED_BY_USER)]
    public async Task TwoPluginsOfTheSameAuthorityBlockEachOther(int authority)
    {
        using var first = await ToolPluginSample.LoadAsync(name: "First");
        using var second = await ToolPluginSample.LoadAsync(OTHER_ID, "Second");
        this.settingsManager.ConfigurationData.ToolPluginConsents = [ToolPluginConsent.To(first, DateTimeOffset.UtcNow)];
        this.trustService.SetPlugins([new ToolPluginCandidate(first, authority), new ToolPluginCandidate(second, authority)]);

        using (Assert.EnterMultipleScope())
        {
            AssertBlocked(this.TrustOf(first), new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_CONFLICT, ToolPluginSample.NAMESPACE, "Second"));
            AssertBlocked(this.TrustOf(second), new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_CONFLICT, ToolPluginSample.NAMESPACE, "First"));
        }
    }

    [Test]
    public async Task PluginsWithNamespacesOfTheirOwnDoNotConcernEachOther()
    {
        using var first = await ToolPluginSample.LoadAsync();
        using var second = await ToolPluginSample.LoadAsync(OTHER_ID, pluginNamespace: "acme_hr");
        this.trustService.SetPlugins([new ToolPluginCandidate(first, DEPLOYED), new ToolPluginCandidate(second, INSTALLED_BY_USER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.TrustOf(first).Status, Is.EqualTo(ToolPluginTrustStatus.TRUSTED));
            Assert.That(this.TrustOf(second).Status, Is.EqualTo(ToolPluginTrustStatus.NEEDS_CONSENT));
        }
    }

    [Test]
    public async Task ANamespaceOfTheAppIsTakenEvenForTheOrganization()
    {
        using var plugin = await ToolPluginSample.LoadAsync(pluginNamespace: "files");
        this.trustService.ReserveNamespacesOfApp(["files", "web_search"]);
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, DEPLOYED)]);

        AssertBlocked(this.TrustOf(plugin), new ToolPluginBlockReason(ToolPluginBlockReasonKind.NAMESPACE_OF_APP, "files"));
    }

    [Test]
    public async Task AnotherReasonOfABlockCountsAsAChange()
    {
        using var first = await ToolPluginSample.LoadAsync(name: "First");
        using var second = await ToolPluginSample.LoadAsync(OTHER_ID, "Second");
        this.trustService.SetPlugins([new ToolPluginCandidate(first, INSTALLED_BY_USER), new ToolPluginCandidate(second, INSTALLED_BY_USER)]);
        var statusBefore = this.TrustOf(first).Status;

        this.Rules.AllowUserInstalledToolPlugins = false;
        var hasChanged = this.trustService.Refresh();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(statusBefore, Is.EqualTo(ToolPluginTrustStatus.BLOCKED));
            Assert.That(this.TrustOf(first).Status, Is.EqualTo(ToolPluginTrustStatus.BLOCKED));
            Assert.That(hasChanged, Is.True, "The plugin page has to show the new reason.");
        }
    }

    [Test]
    public void EveryReasonHasATextOfItsOwn()
    {
        var texts = Enum.GetValues<ToolPluginBlockReasonKind>().Select(kind => new ToolPluginBlockReason(kind, "the subject", "the detail").Describe()).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts, Is.Unique);
            Assert.That(texts, Has.None.EqualTo("The plugin may not be used."), "This text is for a kind nobody described.");
        }
    }

    #endregion

    #region The consent

    [Test]
    public async Task TheConsentMakesAPluginTrusted()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);
        var statusBefore = this.TrustOf(plugin).Status;

        var isTrusted = await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        var consent = this.settingsManager.ConfigurationData.ToolPluginConsents.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(statusBefore, Is.EqualTo(ToolPluginTrustStatus.NEEDS_CONSENT));
            Assert.That(isTrusted, Is.True);
            Assert.That(this.TrustOf(plugin).Status, Is.EqualTo(ToolPluginTrustStatus.TRUSTED));
            Assert.That(this.TrustOf(plugin).Source, Is.EqualTo(ToolPluginTrustSource.USER_INSTALLED));
            Assert.That(consent.PluginId, Is.EqualTo(plugin.Id));
            Assert.That(consent.PluginHash, Is.EqualTo(plugin.Snapshot.Hash));
            Assert.That(consent.Namespace, Is.EqualTo(ToolPluginSample.NAMESPACE));
            Assert.That(consent.FileHashes, Is.EquivalentTo(plugin.Snapshot.FileHashes));
            Assert.That(consent.ToolHashes.Keys, Is.EqualTo(new[] { "look_up" }));
            Assert.That(consent.CollectionHashes.Keys, Is.EqualTo(new[] { "glossary" }));
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.EqualTo(new[] { plugin.Id }), "Whoever consents wants to use the plugin.");
            Assert.That(this.trustService.IsUsable(plugin), Is.True);
        }
    }

    [Test]
    public async Task OnlyTheReviewRecordsAConsent()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);

        var isTrusted = await this.trustService.EnableAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isTrusted, Is.False);
            Assert.That(this.TrustOf(plugin).Status, Is.EqualTo(ToolPluginTrustStatus.NEEDS_CONSENT));
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents, Is.Empty, "Nobody read what the plugin does.");
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.Empty);
        }
    }

    [Test]
    public async Task APluginOfTheOrganizationIsIntroducedBeforeItCanBeSwitchedOnDirectly()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, DEPLOYED)]);

        var isEnabledWithoutReview = await this.trustService.EnableAsync(plugin.Id, plugin.Snapshot.Hash);
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        await this.trustService.DisableAsync(plugin.Id);
        var isEnabledOnceIntroduced = await this.trustService.EnableAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isEnabledWithoutReview, Is.False);
            Assert.That(isEnabledOnceIntroduced, Is.True);
        }
    }

    [Test]
    public async Task SwitchingAPluginOffKeepsTheConsent()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);
        var showsPluginBefore = this.trustService.ShowsPluginBeforeEnabling(this.TrustOf(plugin));
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        await this.trustService.DisableAsync(plugin.Id);
        var isUsableWhileOff = this.trustService.IsUsable(plugin);
        var showsPluginAgain = this.trustService.ShowsPluginBeforeEnabling(this.TrustOf(plugin));
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(showsPluginBefore, Is.True);
            Assert.That(isUsableWhileOff, Is.False);
            Assert.That(showsPluginAgain, Is.False, "The user consented to this very version already.");
            Assert.That(this.trustService.IsUsable(plugin), Is.True);
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task EnablingAPluginTwiceListsItOnce()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, DEPLOYED)]);

        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.EqualTo(new[] { plugin.Id }));
            Assert.That(this.settingsManager.ConfigurationData.IntroducedToolPlugins, Is.EqualTo(new[] { plugin.Id }));
        }
    }

    [Test]
    public async Task APluginOfTheOrganizationIsIntroducedOnce()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var newVersion = await ToolPluginSample.LoadAsync(changes: "-- A new version.");
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, DEPLOYED)]);
        var showsPluginBefore = this.trustService.ShowsPluginBeforeEnabling(this.TrustOf(plugin));
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        var showsPluginAgain = this.trustService.ShowsPluginBeforeEnabling(this.TrustOf(plugin));

        this.trustService.SetPlugins([new ToolPluginCandidate(newVersion, DEPLOYED)]);
        var showsNewVersion = this.trustService.ShowsPluginBeforeEnabling(this.TrustOf(newVersion));

        // The same plugin, but nobody vouches for it anymore:
        this.trustService.SetPlugins([new ToolPluginCandidate(newVersion, INSTALLED_BY_USER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(showsPluginBefore, Is.True);
            Assert.That(showsPluginAgain, Is.False);
            Assert.That(showsNewVersion, Is.False, "The organization vouches for its new version as well.");
            Assert.That(this.TrustOf(newVersion).Status, Is.EqualTo(ToolPluginTrustStatus.NEEDS_CONSENT), "Having seen a plugin of the organization is no consent.");
            Assert.That(this.trustService.ShowsPluginBeforeEnabling(this.TrustOf(newVersion)), Is.True);
        }
    }

    [Test]
    public async Task AnEnforcedPluginCannotBeSwitchedOff()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = plugin.Snapshot.Hash, Activate = true });
        ToolPluginCandidate[] candidates = [new(plugin, DEPLOYED)];
        this.trustService.SetPlugins(candidates);
        this.settingsManager.ConfigurationData.EnabledPlugins.Add(plugin.Id);
        PluginFactory.RefreshToolPluginActivations(candidates);

        await this.trustService.DisableAsync(plugin.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.trustService.IsUsable(plugin), Is.True);
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.EqualTo(new[] { plugin.Id }), "The settings must not claim the opposite of what the user sees.");
        }
    }

    [Test]
    public async Task AChangedPluginNeedsANewConsent()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: "TOOLS.look_up.DescriptionForLLM = 'Finds every term.'");
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        this.trustService.SetPlugins([new ToolPluginCandidate(changedPlugin, INSTALLED_BY_USER)]);
        var trustOfTheChange = this.TrustOf(changedPlugin);
        await this.trustService.EnableAfterReviewAsync(changedPlugin.Id, changedPlugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(trustOfTheChange.Status, Is.EqualTo(ToolPluginTrustStatus.NEEDS_CONSENT));
            Assert.That(trustOfTheChange.Consent?.PluginHash, Is.EqualTo(plugin.Snapshot.Hash), "The earlier consent stays, so that the user sees what is different.");
            Assert.That(this.trustService.TryGetTrust(plugin, out _), Is.False, "The earlier version does not run anymore.");
            Assert.That(this.TrustOf(changedPlugin).Status, Is.EqualTo(ToolPluginTrustStatus.TRUSTED));
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents.Select(consent => consent.PluginHash), Is.EqualTo(new[] { changedPlugin.Snapshot.Hash }), "One consent per plugin is kept.");
        }
    }

    [Test]
    public async Task TheConsentKeepsThePermissionsAsThePluginWroteThem()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: $"hr_read = {{ Statement = 'SELECT 1', Kind = 'DATABASE', Justification = 'Reads the employees.' }}, {RUN_PERMISSION}");
        using var pluginWithoutPermissions = await ToolPluginSample.LoadAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow).PermissionsJson, Is.EqualTo("""{"convert":{"Justification":"Converts files.","Kind":"PROCESS"},"hr_read":{"Justification":"Reads the employees.","Kind":"DATABASE","Statement":"SELECT 1"}}"""), "Also a field which no capability reads belongs to it, with sorted keys.");
            Assert.That(ToolPluginConsent.To(pluginWithoutPermissions, DateTimeOffset.UtcNow).PermissionsJson, Is.EqualTo("{}"));
        }
    }

    [Test]
    public async Task AConsentToAnotherNamespaceDoesNotCount()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var consent = ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow);
        var coversBefore = consent.Covers(plugin);
        consent.Namespace = "acme_hr";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(coversBefore, Is.True);
            Assert.That(consent.Covers(plugin), Is.False);
        }
    }

    [Test]
    public async Task NobodyConsentsToAVersionTheyDidNotSee()
    {
        using var seenPlugin = await ToolPluginSample.LoadAsync();
        using var runningPlugin = await ToolPluginSample.LoadAsync(changes: "-- Changed while the user was reading.");
        this.trustService.SetPlugins([new ToolPluginCandidate(runningPlugin, INSTALLED_BY_USER)]);

        var isTrusted = await this.trustService.EnableAfterReviewAsync(seenPlugin.Id, seenPlugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isTrusted, Is.False);
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents, Is.Empty);
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.Empty);
            Assert.That(this.TrustOf(runningPlugin).Status, Is.EqualTo(ToolPluginTrustStatus.NEEDS_CONSENT));
        }
    }

    [Test]
    public async Task ABlockedPluginTakesNoConsent()
    {
        using var plugin = await ToolPluginSample.LoadAsync(permissions: READ_PERMISSION);
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);

        var isTrusted = await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isTrusted, Is.False);
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents, Is.Empty);
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.Empty);
        }
    }

    [Test]
    public async Task ADeployedPluginNeedsNoConsent()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, DEPLOYED)]);

        var isTrusted = await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isTrusted, Is.True);
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents, Is.Empty);
        }
    }

    [Test]
    public async Task ARefreshTellsWhetherADecisionChanged()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);
        var withoutChange = this.trustService.Refresh();
        this.Rules.AllowUserInstalledToolPlugins = false;
        var withChange = this.trustService.Refresh();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutChange, Is.False);
            Assert.That(withChange, Is.True);
            Assert.That(this.TrustOf(plugin).Status, Is.EqualTo(ToolPluginTrustStatus.BLOCKED));
        }
    }

    #endregion

    #region Preview and switch

    [Test]
    public async Task ATrustedPluginWorksOnlyWhileItIsSwitchedOn()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, DEPLOYED)]);
        var isUsableBefore = this.trustService.IsUsable(plugin);
        this.settingsManager.ConfigurationData.EnabledPlugins.Add(plugin.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isUsableBefore, Is.False, "Deploying a plugin does not switch it on.");
            Assert.That(this.trustService.IsUsable(plugin), Is.True);
        }
    }

    [Test]
    public async Task ASwitchedOnPluginWithoutConsentIsNotUsable()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);
        this.settingsManager.ConfigurationData.EnabledPlugins.Add(plugin.Id);

        Assert.That(this.trustService.IsUsable(plugin), Is.False);
    }

    [Test]
    public async Task WithoutThePreviewNothingWorksAndNothingGetsLost()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);
        await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);
        var isUsableWithPreview = this.trustService.IsUsable(plugin);

        this.settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Clear();
        this.trustService.Refresh();
        var isUsableWithoutPreview = this.trustService.IsUsable(plugin);
        var consentsWithoutPreview = this.settingsManager.ConfigurationData.ToolPluginConsents.Count;

        this.settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_TOOL_PLUGINS_2026);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isUsableWithPreview, Is.True);
            Assert.That(isUsableWithoutPreview, Is.False);
            Assert.That(consentsWithoutPreview, Is.EqualTo(1));
            Assert.That(this.trustService.IsUsable(plugin), Is.True, "Switching the preview on again must not ask for a new consent.");
        }
    }

    [Test]
    public async Task WithoutThePreviewNobodyConsents()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.settingsManager.ConfigurationData.App.EnabledPreviewFeatures.Clear();
        this.trustService.SetPlugins([new ToolPluginCandidate(plugin, INSTALLED_BY_USER)]);

        var isTrusted = await this.trustService.EnableAfterReviewAsync(plugin.Id, plugin.Snapshot.Hash);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isTrusted, Is.False);
            Assert.That(this.settingsManager.ConfigurationData.ToolPluginConsents, Is.Empty);
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.Empty);
        }
    }

    [Test]
    public async Task AnOrganizationKeepsADeployedPluginSwitchedOn()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = plugin.Snapshot.Hash, Activate = true });
        ToolPluginCandidate[] candidates = [new(plugin, DEPLOYED)];
        this.trustService.SetPlugins(candidates);

        PluginFactory.RefreshToolPluginActivations(candidates);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PluginFactory.IsToolPluginActivationEnforced(plugin.Id), Is.True);
            Assert.That(this.settingsManager.ConfigurationData.EnabledPlugins, Is.Empty, "What the organization enforces is not a choice of the user.");
            Assert.That(this.trustService.IsUsable(plugin), Is.True);
        }
    }

    [Test]
    public async Task ADefaultOfTheOrganizationLeavesTheChoiceToTheUser()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = plugin.Snapshot.Hash, Activate = true, AllowUserOverride = true });
        ToolPluginCandidate[] candidates = [new(plugin, DEPLOYED)];
        this.trustService.SetPlugins(candidates);

        var wereSettingsChanged = PluginFactory.RefreshToolPluginActivations(candidates);
        var isUsableByDefault = this.trustService.IsUsable(plugin);

        // The user switches the plugin off, and the plugins load again:
        this.settingsManager.ConfigurationData.EnabledPlugins.Remove(plugin.Id);
        var wereSettingsChangedAgain = PluginFactory.RefreshToolPluginActivations(candidates);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wereSettingsChanged, Is.True);
            Assert.That(isUsableByDefault, Is.True);
            Assert.That(PluginFactory.IsToolPluginActivationOrganizationDefault(plugin.Id), Is.True);
            Assert.That(PluginFactory.IsToolPluginActivationEnforced(plugin.Id), Is.False);
            Assert.That(wereSettingsChangedAgain, Is.False);
            Assert.That(this.trustService.IsUsable(plugin), Is.False, "The default applies once.");
        }
    }

    [Test]
    public async Task AnOrganizationDoesNotSwitchOnACopyItDidNotDeploy()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        this.Rules.ApprovedToolPlugins.Add(new() { PluginHash = plugin.Snapshot.Hash, Activate = true });
        ToolPluginCandidate[] candidates = [new(plugin, INSTALLED_BY_USER)];
        this.trustService.SetPlugins(candidates);

        PluginFactory.RefreshToolPluginActivations(candidates);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.TrustOf(plugin).Status, Is.EqualTo(ToolPluginTrustStatus.TRUSTED));
            Assert.That(PluginFactory.IsToolPluginActivationEnforced(plugin.Id), Is.False);
            Assert.That(this.trustService.IsUsable(plugin), Is.False);
        }
    }

    #endregion

    private ToolPluginTrust Decide(ToolPluginCandidate candidate)
    {
        this.trustService.SetPlugins([candidate]);
        return this.TrustOf(candidate.Plugin);
    }

    private ToolPluginTrust TrustOf(PluginTools plugin)
    {
        Assert.That(this.trustService.TryGetTrust(plugin, out var trust), Is.True, "Every running plugin has a decision.");
        return trust!;
    }

    private static void AssertTrust(ToolPluginTrust trust, ToolPluginTrustSource source, ToolPluginTrustStatus status)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(trust.Source, Is.EqualTo(source));
            Assert.That(trust.Status, Is.EqualTo(status));
            Assert.That(trust.BlockReasons, Is.Empty);
        }
    }

    private static void AssertBlocked(ToolPluginTrust trust, params ToolPluginBlockReason[] reasons)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(trust.Status, Is.EqualTo(ToolPluginTrustStatus.BLOCKED));
            Assert.That(trust.BlockReasons, Is.EqualTo(reasons));
        }
    }

    private sealed record TestPermission(string Key, string Kind, string Justification) : ToolPluginPermission(Key, Kind, Justification, null);

    /// <summary>
    /// A capability which offers nothing: it only reads its permissions and answers what its policy says.
    /// </summary>
    /// <param name="kind">The kind of its permissions.</param>
    /// <param name="objection">What its policy objects to every permission, or null when it allows them.</param>
    private sealed class TestCapability(string kind, string? objection) : IToolPluginCapability
    {
        public string Kind => kind;

        public bool TryParsePermission(string key, LuaTable table, [NotNullWhen(true)] out ToolPluginPermission? permission, out string issue)
        {
            permission = new TestPermission(key, kind, table["Justification"].Read<string>());
            issue = string.Empty;
            return true;
        }

        public ToolOutboundData GetOutboundData(ToolPluginPermission permission) => ToolOutboundData.NONE;

        public IReadOnlyList<string> DescribeForConsent(ToolPluginPermission permission, ToolPluginConnection? connection) => [];

        public string? CheckPolicy(ToolPluginPermission permission, ToolPluginTrustSource source, SettingsManager settings) => objection;

        public void Inject(LuaTable ctx, ToolPluginCallScope scope)
        {
        }
    }
}