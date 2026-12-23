using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;

using Lua;
using Lua.Standard;

namespace AIStudio.Tests.Tools.PluginSystem;

/// <summary>
/// Checks how AI Studio reads and combines the approvals with which organizations vouch for assistant and tool plugins.
/// </summary>
/// <remarks>
/// Both types of plugins share the code, so every test runs for the approvals of both. Which
/// configuration plugins may approve anything is checked in ToolPluginApprovalsTests.
/// </remarks>
[TestFixture(typeof(DataAssistantPluginEnterpriseApproval))]
[TestFixture(typeof(DataToolPluginApproval))]
public sealed class PluginApprovalsTests<TApproval> where TApproval : class, IPluginApproval, new()
{
    private const string SETTING_NAME = "Test.ApprovedPlugins";
    private const string PLUGIN_KIND = "test plugin";

    private static readonly Guid CONFIG_PLUGIN_ID = Guid.Parse("8e4b1f60-73ad-4c92-a5e1-2d9c06b7f384");

    [Test]
    public async Task AnApprovalIsAHashOrATable()
    {
        var approvals = await ReadAsync("""
            {
                " abc1 ",
                { PluginHash = "abc2", DisplayName = "Übersetzer ş 日本", Comment = "Checked.", ApprovedBy = "IT", ApprovedAtUtc = "2026-12-01T10:00:00+02:00", Activate = true, AllowUserOverride = true },
            }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(approvals.Select(approval => approval.PluginHash), Is.EqualTo(new[] { "ABC1", "ABC2" }));
            Assert.That(approvals[0].Activate, Is.False);
            Assert.That(approvals[1].DisplayName, Is.EqualTo("Übersetzer ş 日本"));
            Assert.That(approvals[1].Comment, Is.EqualTo("Checked."));
            Assert.That(approvals[1].ApprovedBy, Is.EqualTo("IT"));
            Assert.That(approvals[1].ApprovedAtUtc, Is.EqualTo(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)));
            Assert.That(approvals[1].Activate, Is.True);
            Assert.That(approvals[1].AllowUserOverride, Is.True);
        }
    }

    [Test]
    public async Task WhatCannotBeReadIsLeftOut()
    {
        var approvals = await ReadAsync("""{ "", 42, { DisplayName = "No hash" }, { PluginHash = " " }, { PluginHash = "abc1", Activate = "yes", ApprovedAtUtc = "soon" } }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(approvals.Select(approval => approval.PluginHash), Is.EqualTo(new[] { "ABC1" }));
            Assert.That(approvals.Single().Activate, Is.False, "Only true asks for the activation.");
            Assert.That(approvals.Single().ApprovedAtUtc, Is.Null);
        }
    }

    [TestCase("nil")]
    [TestCase("'abc1'")]
    public async Task WithoutAListThereAreNoApprovals(string value)
    {
        var settingsTable = await CreateSettingsTableAsync(value);

        Assert.That(PluginApprovals.TryRead<TApproval>(settingsTable, SETTING_NAME, CONFIG_PLUGIN_ID, PLUGIN_KIND, out var approvals), Is.False);
        Assert.That(approvals, Is.Empty);
    }

    [TestCase(false, false, false, false, ExpectedResult = "False, False")]
    [TestCase(true, true, false, false, ExpectedResult = "True, True", TestName = "WhoDoesNotAskForTheActivationSaysNothingAboutIt")]
    [TestCase(true, true, true, true, ExpectedResult = "True, True")]
    [TestCase(true, true, true, false, ExpectedResult = "True, False", TestName = "OneLockIsEnough")]
    [TestCase(false, true, true, false, ExpectedResult = "True, False")]
    public string TwoApprovalsOfOnePluginAreCombined(bool firstActivates, bool firstAllowsOverride, bool secondActivates, bool secondAllowsOverride)
    {
        var first = new TApproval { PluginHash = "ABC1", Activate = firstActivates, AllowUserOverride = firstAllowsOverride };
        var second = new TApproval { PluginHash = "ABC1", Activate = secondActivates, AllowUserOverride = secondAllowsOverride };

        var combined = PluginApprovals.Combine([first, second]).Single();
        var combinedInReverse = PluginApprovals.Combine([second, first]).Single();

        Assert.That(PluginApprovals.HaveSameEffect([combined], [combinedInReverse]), Is.True, "The order in which the plugins contribute must not matter.");
        return $"{combined.Activate}, {combined.AllowUserOverride}";
    }

    [Test]
    public void AnotherOrderOrCommentIsNoChange()
    {
        TApproval[] current = [new() { PluginHash = "ABC1" }, new() { PluginHash = "ABC2", Comment = "Old" }];
        TApproval[] reordered = [new() { PluginHash = "ABC2", Comment = "New" }, new() { PluginHash = "ABC1" }];
        TApproval[] activated = [new() { PluginHash = "ABC1", Activate = true }, new() { PluginHash = "ABC2" }];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PluginApprovals.HaveSameEffect(current, reordered), Is.True);
            Assert.That(PluginApprovals.HaveSameEffect(current, activated), Is.False);
            Assert.That(PluginApprovals.HaveSameEffect(current, current[..1]), Is.False);
        }
    }

    private static async Task<List<TApproval>> ReadAsync(string value)
    {
        var settingsTable = await CreateSettingsTableAsync(value);
        Assert.That(PluginApprovals.TryRead<TApproval>(settingsTable, SETTING_NAME, CONFIG_PLUGIN_ID, PLUGIN_KIND, out var approvals), Is.True);
        return approvals;
    }

    private static async Task<LuaTable> CreateSettingsTableAsync(string value)
    {
        var state = LuaState.Create();
        state.OpenBasicLibrary();
        await state.DoStringAsync($$"""SETTINGS = { ["{{SETTING_NAME}}"] = {{value}} }""");
        return state.Environment["SETTINGS"].Read<LuaTable>();
    }
}