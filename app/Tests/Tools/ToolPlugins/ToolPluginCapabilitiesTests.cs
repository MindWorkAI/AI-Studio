using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;

using Lua;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks how tool plugins get what the host offers beyond Lua: who reads a permission, which tool
/// gets the functions, and where its arguments go.
/// </summary>
/// <remarks>
/// AI Studio registers no capability yet, so the tests bring two of their own. The plugin has two
/// tools: query uses permissions, plain uses none. The manifest reader finds the capabilities through
/// Program.SERVICE_PROVIDER, as in the app.
/// </remarks>
[TestFixture]
public sealed class ToolPluginCapabilitiesTests
{
    private const string SECRET = "synthetic-sëcret-4711";

    private const string READ_PERMISSION = "hr_read = { Kind = 'DATABASE', Justification = 'Reads the employees.', Connection = 'hr_db' }";

    private readonly TestCapability database = new("DATABASE", ToolOutboundData.CONFIGURED_SERVICE);
    private readonly TestCapability web = new("WEB", ToolOutboundData.THIRD_PARTY_QUERIES);

    private ToolPluginCapabilities capabilities = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void RegisterCapabilities()
    {
        this.capabilities = new ToolPluginCapabilities([this.database, this.web]);
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.capabilities).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreServiceProvider()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    #region Reading permissions

    [Test]
    public async Task TheCapabilityOfItsKindReadsAPermission()
    {
        using var plugin = await LoadAsync($"{READ_PERMISSION}, news = {{ Kind = 'WEB', Justification = 'Reads the news.' }}", "'hr_read', 'news'");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(plugin.Manifest.Permissions, Is.EqualTo(new ToolPluginPermission[]
            {
                new TestPermission("hr_read", "DATABASE", "Reads the employees.", "hr_db"),
                new TestPermission("news", "WEB", "Reads the news.", null),
            }));
            Assert.That(plugin.Manifest.GetUsedPermissions(Tool(plugin, "query")), Has.Count.EqualTo(2));
            Assert.That(plugin.Manifest.GetUsedPermissions(Tool(plugin, "plain")), Is.Empty);
        }
    }

    [Test]
    public async Task WhatTheCapabilityRefusesIsAnIssueOfThePlugin()
    {
        using var plugin = await LoadAsync("hr_read = { Kind = 'DATABASE' }", "'hr_read'");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.EqualTo(new[] { "The permission 'hr_read' needs a Justification." }), "The tool which uses the permission must not add an issue of its own.");
            Assert.That(plugin.IsValid, Is.False);
            Assert.That(plugin.Manifest, Is.SameAs(ToolPluginManifest.NONE));
        }
    }

    [TestCase("PROCESS")]
    [TestCase("database")]
    public async Task AKindNobodyProvidesNeedsANewerVersion(string kind)
    {
        using var plugin = await LoadAsync($"hr_read = {{ Kind = '{kind}', Justification = 'Reads the employees.' }}", "'hr_read'");

        Assert.That(plugin.Issues, Is.EqualTo(new[] { ToolPluginIssues.UnknownKind("hr_read", kind) }));
    }

    [Test]
    public async Task APermissionNamesADeclaredConnection()
    {
        using var plugin = await LoadAsync("hr_read = { Kind = 'DATABASE', Justification = 'Reads the employees.', Connection = 'payroll' }", "'hr_read'");

        Assert.That(plugin.Issues, Is.EqualTo(new[] { ToolPluginIssues.UnknownConnection("hr_read", "payroll") }));
    }

    [Test]
    public async Task APermissionHoldsOnlyData()
    {
        using var plugin = await LoadAsync("hr_read = { Kind = 'DATABASE', Justification = 'Reads the employees.', OnRead = function() end }", "'hr_read'");

        Assert.That(plugin.Issues, Is.EqualTo(new[] { ToolPluginIssues.PermissionIsNoData("hr_read") }), "Two versions of a permission can only be compared when all of it is data.");
    }

    [Test]
    public void TwoCapabilitiesOfOneKindAreAMistake() => Assert.That(() => new ToolPluginCapabilities([this.database, new TestCapability("DATABASE", ToolOutboundData.NONE)]), Throws.ArgumentException);

    #endregion

    #region Where the arguments go

    [TestCase("", ToolOutboundData.NONE)]
    [TestCase("'hr_read'", ToolOutboundData.CONFIGURED_SERVICE)]
    [TestCase("'hr_read', 'news'", ToolOutboundData.THIRD_PARTY_QUERIES)]
    [TestCase("'news', 'hr_read'", ToolOutboundData.THIRD_PARTY_QUERIES)]
    public async Task TheMostOpenPermissionDecidesWhereTheArgumentsGo(string uses, ToolOutboundData expected)
    {
        using var plugin = await LoadAsync($"{READ_PERMISSION}, news = {{ Kind = 'WEB', Justification = 'Reads the news.' }}", uses);

        Assert.That(this.capabilities.GetOutboundData(plugin.Manifest.GetUsedPermissions(Tool(plugin, "query"))), Is.EqualTo(expected));
    }

    #endregion

    #region Asking the user

    [Test]
    public async Task TheCapabilityDescribesItsPermissionWithTheConnection()
    {
        using var plugin = await LoadAsync($"{READ_PERMISSION}, news = {{ Kind = 'WEB', Justification = 'Reads the news.' }}", "'hr_read', 'news'");

        Assert.That(plugin.Manifest.Permissions.SelectMany(permission => this.capabilities.DescribeForConsent(permission, plugin.Manifest)), Is.EqualTo(new[] { "DATABASE through HR database", "WEB without a connection" }));
    }

    #endregion

    #region Running tools

    [Test]
    public async Task OnlyAToolWhichUsesAPermissionGetsTheFunctions()
    {
        using var plugin = await LoadAsync(READ_PERMISSION, "'hr_read'");

        var query = await this.RunAsync(plugin, "query");
        var plain = await this.RunAsync(plugin, "plain");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(query.TextContent, Is.EqualTo("DATABASE: table, WEB: nil"));
            Assert.That(plain.TextContent, Is.EqualTo("DATABASE: nil, WEB: nil"), "The plugin declares the permission, but this tool does not name it in Uses.");
        }
    }

    [Test]
    public async Task ACapabilityIsAskedOncePerCallAndSeesOnlyTheUsedPermissions()
    {
        const string PERMISSIONS = $"{READ_PERMISSION}, hr_count = {{ Kind = 'DATABASE', Justification = 'Counts.' }}, hr_write = {{ Kind = 'DATABASE', Justification = 'Writes.' }}";
        using var plugin = await LoadAsync(PERMISSIONS, "'hr_read', 'hr_count'");
        this.database.InjectedPermissions.Clear();

        await this.RunAsync(plugin, "query");

        Assert.That(this.database.InjectedPermissions, Is.EqualTo(new[] { "hr_count, hr_read" }));
    }

    [Test]
    public async Task ARefusalOfACapabilityCountsAlsoWhenThePluginCatchesIt()
    {
        using var plugin = await LoadAsync(READ_PERMISSION, "'hr_read'", "pcall(ctx.DATABASE.refuse) return 'Done anyway.'");

        Assert.That(async () => await this.RunAsync(plugin, "query"), Throws.TypeOf<ToolExecutionBlockedException>().With.Message.EqualTo("Only one statement per call."));
    }

    [Test]
    public async Task AFailureOfACapabilityHoldsNoSecret()
    {
        using var plugin = await LoadAsync(READ_PERMISSION, "'hr_read'", "return ctx.DATABASE.fail()");
        var logger = new LogRecorder();

        var exception = await Assert.ThrowsAsync<ToolPluginExecutionException>(async () => await this.RunAsync(plugin, "query", logger));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.ToString(), Does.Not.Contain(SECRET));
            Assert.That(logger.Lines, Is.Not.Empty);
            Assert.That(logger.Lines, Has.None.Contain(SECRET));
        }
    }

    #endregion

    /// <summary>
    /// Loads a plugin with the tools query and plain, which both report the capabilities they find in ctx.
    /// </summary>
    /// <param name="permissions">The entries of the table PERMISSIONS.</param>
    /// <param name="uses">The keys the tool query lists in Uses.</param>
    /// <param name="execute">The body of the Execute function of query.</param>
    private static async Task<PluginTools> LoadAsync(string permissions, string uses, string execute = "return report(ctx)")
    {
        var code = $$"""
            ID = "a1c5e7d9-2b4f-4a6c-8e0d-3f5b7c9d1e2a"
            NAME = "Capability tests"
            DESCRIPTION = "A tool plugin for the tests of the capabilities."
            VERSION = "1.0.0"
            TYPE = "TOOL"
            AUTHORS = {"MindWork AI"}
            SUPPORT_CONTACT = "MindWork AI"
            SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio"
            CATEGORIES = {"CORE"}
            TARGET_GROUPS = {"EVERYONE"}
            IS_MAINTAINED = true
            DEPRECATION_MESSAGE = ""
            NAMESPACE = "tests"
            CONNECTIONS = {
                hr_db = { Name = "HR database", Fields = { password = { Title = "Password", Secret = true } } },
            }
            PERMISSIONS = { {{permissions}} }
            COLLECTIONS = {
                all = {
                    Name = "All", Description = "All tools.", DescriptionForLLM = "All tools.",
                    MinimumConfidence = "MEDIUM", DataSecurity = "SELF_HOSTED",
                    Tools = { "query", "plain" },
                },
            }

            local function report(ctx) return "DATABASE: " .. type(ctx.DATABASE) .. ", WEB: " .. type(ctx.WEB) end

            TOOLS = {
                query = {
                    Title = "Query", Description = "Uses permissions.", DescriptionForLLM = "Uses permissions.",
                    Confirmation = "The AI wants to run the test.", Effect = "READ",
                    Uses = { {{uses}} },
                    Execute = function(args, ctx) {{execute}} end,
                },
                plain = {
                    Title = "Plain", Description = "Uses none.", DescriptionForLLM = "Uses none.",
                    Confirmation = "The AI wants to run the test.", Effect = "READ",
                    Execute = function(args, ctx) return report(ctx) end,
                },
            }
            """;

        var plugin = await PluginFactory.Load(null, code);
        Assert.That(plugin, Is.TypeOf<PluginTools>(), string.Join(" ", plugin.Issues));
        return (PluginTools)plugin;
    }

    private static ToolPluginTool Tool(PluginTools plugin, string key) => plugin.Manifest.Tools.Single(tool => tool.Key == key);

    private async Task<ToolExecutionResult> RunAsync(PluginTools plugin, string toolKey, ILogger<ToolPluginRuntime>? logger = null)
    {
        Assert.That(plugin.IsValid, Is.True, string.Join(" ", plugin.Issues));
        var settings = new Dictionary<string, string> { ["hr_db.password"] = SECRET };
        var scope = ToolPluginCallScope.Create(plugin.Name, plugin.Manifest, Tool(plugin, toolKey), settings, "call-1", "en-US", CancellationToken.None);
        var runtime = new ToolPluginRuntime(this.capabilities, logger ?? NullLogger<ToolPluginRuntime>.Instance);
        using var document = JsonDocument.Parse("{}");
        return await runtime.ExecuteAsync(plugin.Snapshot, document.RootElement.Clone(), scope);
    }

    private sealed record TestPermission(string Key, string Kind, string Justification, string? ConnectionKey) : ToolPluginPermission(Key, Kind, Justification, ConnectionKey);

    /// <summary>
    /// A capability whose functions reach nothing: one refuses the call, one fails with a secret in its message.
    /// </summary>
    private sealed class TestCapability(string kind, ToolOutboundData outboundData) : IToolPluginCapability
    {
        /// <summary>
        /// The keys of the permissions the scope held, one entry per call of Inject.
        /// </summary>
        public List<string> InjectedPermissions { get; } = [];

        public string Kind => kind;

        public bool TryParsePermission(string key, LuaTable table, [NotNullWhen(true)] out ToolPluginPermission? permission, out string issue)
        {
            permission = null;
            issue = string.Empty;
            if (!table["Justification"].TryRead<string>(out var justification))
            {
                issue = $"The permission '{key}' needs a Justification.";
                return false;
            }

            permission = new TestPermission(key, kind, justification, table["Connection"].TryRead<string>(out var connection) ? connection : null);
            return true;
        }

        public ToolOutboundData GetOutboundData(ToolPluginPermission permission) => outboundData;

        public IReadOnlyList<string> DescribeForConsent(ToolPluginPermission permission, ToolPluginConnection? connection) => [connection is null ? $"{kind} without a connection" : $"{kind} through {connection.Name}"];

        public string? CheckPolicy(ToolPluginPermission permission, ToolPluginTrustSource source, SettingsManager settings) => null;

        public void Inject(LuaTable ctx, ToolPluginCallScope scope)
        {
            this.InjectedPermissions.Add(string.Join(", ", scope.Permissions.Select(permission => permission.Key)));
            ctx[kind] = new LuaTable
            {
                ["refuse"] = new LuaFunction((_, _) =>
                {
                    scope.Refuse("Only one statement per call.");
                    throw new ToolExecutionBlockedException("Only one statement per call.");
                }),
                ["fail"] = new LuaFunction((_, _) => throw new InvalidOperationException($"Login failed with {scope.Secrets["hr_db.password"]}.")),
            };
        }
    }

    /// <summary>
    /// Keeps every line the runtime writes into the log.
    /// </summary>
    private sealed class LogRecorder : ILogger<ToolPluginRuntime>
    {
        private readonly List<string> lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (this.lines)
                    return this.lines.ToList();
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (this.lines)
                this.lines.Add(formatter(state, exception) + exception);
        }
    }
}