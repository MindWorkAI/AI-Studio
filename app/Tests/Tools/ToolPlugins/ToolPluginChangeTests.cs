using AIStudio.Tools.PluginSystem.ToolPlugins;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks what the user reads about a tool plugin which changed since they consented to it.
/// </summary>
/// <remarks>
/// A change the list leaves out is one the user agrees to without knowing about it.
/// </remarks>
[TestFixture]
public sealed class ToolPluginChangeTests
{
    private const string CONNECTION = "CONNECTIONS = { hr_db = { Name = 'Employees', Fields = { user = { Title = 'User name' }, password = { Title = 'Password', Secret = true } } } }";

    private static readonly ToolPluginChange CHANGED_CODE = new(ToolPluginChangeArea.FILE, ToolPluginChangeKind.CHANGED, "plugin.lua");

    [Test]
    public async Task TheSameVersionHasNoChanges()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: CONNECTION);

        Assert.That(ToolPluginChange.Between(ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow), plugin), Is.Empty);
    }

    [TestCase("TOOLS.look_up.Parameters.properties.term.description = 'Any term.'", TestName = "The arguments of a tool")]
    [TestCase("TOOLS.look_up.DescriptionForLLM = 'Finds every term.'", TestName = "What the model reads about a tool")]
    [TestCase("TOOLS.look_up.Confirmation = { \"The AI looks something up: '{term}'.\" }", TestName = "What the user confirms")]
    [TestCase("TOOLS.look_up.Effect = 'WRITE'", TestName = "What a tool does to its data")]
    [TestCase("TOOLS.look_up.TimeoutSeconds = 60", TestName = "How long a tool may run")]
    public async Task AChangeOfAToolIsNamed(string change)
    {
        var changes = await ChangesAfterAsync(change);

        Assert.That(changes, Is.EqualTo(new[] { new ToolPluginChange(ToolPluginChangeArea.TOOL, ToolPluginChangeKind.CHANGED, "look_up"), CHANGED_CODE }));
    }

    [TestCase("COLLECTIONS.glossary.SystemPrompt = 'Use your own words.'", TestName = "The instructions of a collection")]
    [TestCase("COLLECTIONS.glossary.DataSecurity = 'ALLOW_ANY'", TestName = "Who may get the data of a collection")]
    [TestCase("COLLECTIONS.glossary.MinimumConfidence = 'LOW'", TestName = "The confidence a collection asks for")]
    public async Task AChangeOfACollectionIsNamed(string change)
    {
        var changes = await ChangesAfterAsync(change);

        Assert.That(changes, Is.EqualTo(new[] { new ToolPluginChange(ToolPluginChangeArea.COLLECTION, ToolPluginChangeKind.CHANGED, "glossary"), CHANGED_CODE }));
    }

    [Test]
    public async Task NewAndRemovedPartsAreNamed()
    {
        var changes = await ChangesAfterAsync("""
            TOOLS.find_term = TOOLS.look_up
            TOOLS.look_up = nil
            COLLECTIONS.glossary.Tools = { "find_term" }
            """);

        Assert.That(changes, Is.EqualTo(new[]
        {
            new ToolPluginChange(ToolPluginChangeArea.COLLECTION, ToolPluginChangeKind.CHANGED, "glossary"),
            new ToolPluginChange(ToolPluginChangeArea.TOOL, ToolPluginChangeKind.ADDED, "find_term"),
            new ToolPluginChange(ToolPluginChangeArea.TOOL, ToolPluginChangeKind.REMOVED, "look_up"),
            CHANGED_CODE,
        }));
    }

    [Test]
    public async Task ANewConnectionIsNamed()
    {
        var changes = await ChangesAfterAsync(CONNECTION);

        Assert.That(changes, Is.EqualTo(new[] { new ToolPluginChange(ToolPluginChangeArea.CONNECTION, ToolPluginChangeKind.ADDED, "hr_db"), CHANGED_CODE }), "The plugin asks for a password it did not need before.");
    }

    [Test]
    public async Task AFieldWhichIsNoSecretAnymoreIsNamed()
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: CONNECTION);
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: $"{CONNECTION}\nCONNECTIONS.hr_db.Fields.password.Secret = false");

        var changes = ToolPluginChange.Between(ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow), changedPlugin);

        Assert.That(changes, Is.EqualTo(new[] { new ToolPluginChange(ToolPluginChangeArea.CONNECTION, ToolPluginChangeKind.CHANGED, "hr_db"), CHANGED_CODE }), "From then on, the code of the plugin could read the password.");
    }

    [Test]
    public async Task EveryChangedPermissionIsNamed()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var consent = ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow);
        consent.PermissionsJson = """{"hr_read":{"Kind":"DATABASE"}}""";

        Assert.That(ToolPluginChange.Between(consent, plugin), Is.EqualTo(new[] { new ToolPluginChange(ToolPluginChangeArea.PERMISSION, ToolPluginChangeKind.REMOVED, "hr_read") }));
    }

    [TestCase("")]
    [TestCase("no JSON")]
    [TestCase("[]")]
    [TestCase("""{"hr_read":{},"hr_read":{}}""")]
    public async Task PermissionsNobodyCanReadCountAsNone(string permissionsJson)
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        var consent = ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow);
        consent.PermissionsJson = permissionsJson;

        Assert.That(ToolPluginChange.Between(consent, plugin), Is.Empty);
    }

    [Test]
    public async Task AnotherNamespaceComesFirst()
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(pluginNamespace: "terms");

        var changes = ToolPluginChange.Between(ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow), changedPlugin);

        Assert.That(changes, Is.EqualTo(new[] { new ToolPluginChange(ToolPluginChangeArea.NAMESPACE, ToolPluginChangeKind.CHANGED, "terms"), CHANGED_CODE }));
    }

    /// <summary>
    /// Compares the sample plugin with a version of it which a piece of Lua code changed.
    /// </summary>
    private static async Task<IReadOnlyList<ToolPluginChange>> ChangesAfterAsync(string change)
    {
        using var plugin = await ToolPluginSample.LoadAsync();
        using var changedPlugin = await ToolPluginSample.LoadAsync(changes: change);
        return ToolPluginChange.Between(ToolPluginConsent.To(plugin, DateTimeOffset.UtcNow), changedPlugin);
    }
}