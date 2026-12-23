using System.Text.Json;

using AIStudio.Tools;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks how a call of a tool plugin runs: what Lua gets, what comes back, and what never leaves the host.
/// </summary>
/// <remarks>
/// Each test loads a small plugin with a single tool, run, whose Execute function it writes itself.
/// The secret is synthetic. A plugin never sees it through ctx; the tests which need it in the output
/// write it into the code, the way an error message of a server would repeat it.
/// </remarks>
[TestFixture]
public sealed class ToolPluginRuntimeTests
{
    private const string SECRET = "synthetic-sëcret-4711";

    private const string CONNECTIONS = """
        CONNECTIONS = {
            hr_db = { Name = "HR database", Fields = {
                server = { Title = "Server" },
                username = { Title = "User name" },
                password = { Title = "Password", Secret = true },
            } },
        }
        """;

    private static readonly Dictionary<string, string> SETTINGS = new()
    {
        ["hr_db.server"] = "sql.example.org",
        ["hr_db.username"] = "ädä",
        ["hr_db.password"] = SECRET,
    };

    #region What Lua gets

    [Test]
    public async Task TheArgumentsReachLua()
    {
        var plugin = await LoadAsync("return { json = args }", """
            { type = "object", properties = {
                name = { type = "string" },
                tags = { type = "array", items = { type = "string" } },
                filter = { type = "object", properties = { city = { type = "string" } }, required = { "city" } },
            }, required = { "name" } }
            """);

        var result = await RunAsync(plugin, """{ "name": "ä ß € 日本 한", "tags": ["a", "b"], "filter": { "city": "Köln" } }""");

        Assert.That(result.ToModelContent(), Is.EqualTo("""{"filter":{"city":"Köln"},"name":"ä ß € 日本 한","tags":["a","b"]}"""));
    }

    [Test]
    public async Task LuaGetsATableAlsoWithoutArguments()
    {
        var plugin = await LoadAsync("return type(args)");

        var result = await RunAsync(plugin, "null");

        Assert.That(result.ToModelContent(), Is.EqualTo("table"), "A plugin reads args.name without checking args first.");
    }

    [Test]
    public async Task ArgumentsWhichDoNotFitAreRefusedBeforeLuaRuns()
    {
        var plugin = await LoadAsync("""error("Lua ran.")""", """{ type = "object", properties = { count = { type = "integer", minimum = 1, maximum = 10 } } }""");

        Assert.That(async () => await RunAsync(plugin, """{ "count": 11 }"""), Throws.ArgumentException.With.Message.EqualTo("Argument 'count' must be an integer from 1 to 10, but was 11. Leave it out if you do not need it."));
    }

    [Test]
    public async Task CtxHoldsWhatACallMayKnowAndNothingElse()
    {
        var plugin = await LoadAsync("""
            local keys = {}
            for key in pairs(ctx) do keys[#keys + 1] = key end
            table.sort(keys)
            return { text = ctx.call_id .. " " .. ctx.language, json = keys }
            """);

        var result = await RunAsync(plugin);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TextContent, Is.EqualTo("call-1 en-US"));
            Assert.That(result.ToModelContent(), Is.EqualTo("""["call_id","language","log","refuse","settings"]"""), "Nothing of the chat or the provider belongs into ctx.");
        }
    }

    [Test]
    public async Task CtxSettingsHoldNoSecret()
    {
        var plugin = await LoadAsync("return { json = ctx.settings }", connections: CONNECTIONS);

        var result = await RunAsync(plugin, settings: SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ToModelContent(), Is.EqualTo("""{"hr_db":{"server":"sql.example.org","username":"ädä"}}"""));
            Assert.That(result.ToModelContent(), Does.Not.Contain(SECRET));
        }
    }

    [Test]
    public async Task ACallFindsNoGlobalOfAnEarlierCall()
    {
        var plugin = await LoadAsync("""
            COUNTER = (COUNTER or 0) + 1
            return tostring(COUNTER)
            """);

        var first = await RunAsync(plugin);
        var second = await RunAsync(plugin);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.TextContent, Is.EqualTo("1"));
            Assert.That(second.TextContent, Is.EqualTo("1"), "Every call needs a runtime of its own.");
        }
    }

    #endregion

    #region What comes back

    [Test]
    public async Task AStringBecomesText()
    {
        var plugin = await LoadAsync("""return "Hello " .. args.name""", """{ type = "object", properties = { name = { type = "string" } }, required = { "name" } }""");

        var result = await RunAsync(plugin, """{ "name": "Ada" }""");

        Assert.That(result.TextContent, Is.EqualTo("Hello Ada"));
    }

    [Test]
    public async Task ATableBecomesTextJsonAndSources()
    {
        var plugin = await LoadAsync("""
            return {
                text = "Two rows",
                json = { rows = { { name = "Ada", age = 36 }, { name = "Grace", age = 85.5 } }, empty = {}, found = true },
                sources = { { title = "Directory", url = "https://example.org/directory" } },
            }
            """);

        var result = await RunAsync(plugin);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TextContent, Is.EqualTo("Two rows"));
            Assert.That(result.ToModelContent(), Is.EqualTo("""{"empty":[],"found":true,"rows":[{"age":36,"name":"Ada"},{"age":85.5,"name":"Grace"}]}"""), "The model reads json, with its keys sorted.");
            Assert.That(result.Sources, Is.EqualTo(new[] { new Source("Directory", "https://example.org/directory", SourceOrigin.TOOL) }));
        }
    }

    [TestCase("return nil")]
    [TestCase("return { sources = {} }")]
    [TestCase("""return "" """)]
    [TestCase("""return " \n " """)]
    [TestCase("""return { text = "" }""")]
    public async Task NothingBecomesAShortText(string execute)
    {
        var plugin = await LoadAsync(execute);

        var result = await RunAsync(plugin);

        Assert.That(result.TextContent, Is.EqualTo("The tool finished without a result."));
    }

    [TestCase("return 42", "Execute returned a value of the type number")]
    [TestCase("return { data = 1 }", "The table Execute returned has the key data. It may only have the keys text, json, and sources.")]
    [TestCase("return { text = 42 }", "The key text of the result has to be a string.")]
    [TestCase("return { json = { f = function() end } }", "json.f is a function")]
    [TestCase("return { json = { 1, 2, x = 3 } }", "The table json mixes keys")]
    [TestCase("return { json = { [1] = 1, [3] = 3 } }", "The table json mixes keys")]
    [TestCase("return { json = { ok = 0/0 } }", "a number JSON cannot hold")]
    [TestCase("local t = {} t.self = t return { json = t }", "nests deeper than 32 levels")]
    [TestCase("""return { sources = { { title = "Passwords", url = "file:///etc/passwd" } } }""", "Source 1 of the result has the address 'file:///etc/passwd'.")]
    [TestCase("""return { sources = { { title = "Page", url = "https://example.org", extra = true } } }""", "Source 1 of the result has to be a table with the strings title and url")]
    [TestCase("""return { sources = "https://example.org" }""", "The key sources of the result has to be a list")]
    public async Task AResultWhichBreaksTheContractIsRefused(string execute, string problem)
    {
        var plugin = await LoadAsync(execute);

        Assert.That(async () => await RunAsync(plugin), Throws.TypeOf<ToolPluginExecutionException>().With.Message.Contains(problem));
    }

    [Test]
    public async Task AnErrorOfThePluginEndsTheCallWithoutTheOriginal()
    {
        var plugin = await LoadAsync("""error("The table Employees is gone.")""");

        var exception = await Assert.ThrowsAsync<ToolPluginExecutionException>(async () => await RunAsync(plugin));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Message, Does.StartWith("The tool plugin failed: "));
            Assert.That(exception?.Message, Does.Contain("The table Employees is gone."));
            Assert.That(exception?.InnerException, Is.Null, "The executor logs every inner exception, and the original may hold a secret.");
        }
    }

    [Test]
    public async Task ARefusalBlocksTheCall()
    {
        var plugin = await LoadAsync("""ctx.refuse("Only colleagues of the HR department may look this up.")""");

        Assert.That(async () => await RunAsync(plugin), Throws.TypeOf<ToolExecutionBlockedException>().With.Message.EqualTo("Only colleagues of the HR department may look this up."));
    }

    [Test]
    public async Task ARefusalCountsAlsoWhenThePluginCatchesIt()
    {
        var plugin = await LoadAsync("""
            pcall(ctx.refuse, "Not allowed.")
            return "Done anyway."
            """);

        Assert.That(async () => await RunAsync(plugin), Throws.TypeOf<ToolExecutionBlockedException>().With.Message.EqualTo("Not allowed."));
    }

    [Test]
    public async Task ARefusalWithoutAReasonGetsOne()
    {
        var plugin = await LoadAsync("ctx.refuse()");

        Assert.That(async () => await RunAsync(plugin), Throws.TypeOf<ToolExecutionBlockedException>().With.Message.EqualTo("The tool plugin refused the call without giving a reason."));
    }

    #endregion

    #region What never leaves the host

    [TestCase("""return "Connected with the password synthetic-sëcret-4711." """)]
    [TestCase("""return { text = "synthetic-sëcret-4711", json = { ["synthetic-sëcret-4711"] = "synthetic-sëcret-4711" }, sources = { { title = "synthetic-sëcret-4711", url = "https://example.org/?p=synthetic-sëcret-4711" } } }""")]
    public async Task TheResultHoldsNoSecret(string execute)
    {
        var plugin = await LoadAsync(execute, connections: CONNECTIONS);

        var result = await RunAsync(plugin, settings: SETTINGS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TextContent, Does.Not.Contain(SECRET).And.Contain(SecretRedactor.MASK));
            Assert.That(result.JsonContent?.ToJsonString() ?? string.Empty, Does.Not.Contain(SECRET));
            Assert.That(result.Sources.Select(source => source.Title + source.URL), Has.None.Contain(SECRET));
        }
    }

    [TestCase("""error("Login failed for synthetic-sëcret-4711")""", typeof(ToolPluginExecutionException))]
    [TestCase("""ctx.refuse("Login failed for synthetic-sëcret-4711")""", typeof(ToolExecutionBlockedException))]
    [TestCase("""return { json = { [ "synthetic-sëcret-4711" ] = function() end } }""", typeof(ToolPluginExecutionException))]
    public async Task ErrorsAndRefusalsHoldNoSecret(string execute, Type exceptionType)
    {
        var plugin = await LoadAsync(execute, connections: CONNECTIONS);
        var logger = new LogRecorder();

        var exception = await Assert.CatchAsync(async () => await RunAsync(plugin, settings: SETTINGS, logger: logger));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception, Is.TypeOf(exceptionType));
            Assert.That(exception?.Message, Does.Not.Contain(SECRET).And.Contain(SecretRedactor.MASK));
            Assert.That(logger.Lines, Has.None.Contain(SECRET), "The original goes into the log, redacted.");
        }
    }

    [Test]
    public async Task TheLogHoldsNoSecretAndNoBurst()
    {
        var plugin = await LoadAsync("""
            for i = 1, 100 do ctx.log.info("Attempt " .. i .. " with synthetic-sëcret-4711") end
            ctx.log.warn("Done")
            return "ok"
            """, connections: CONNECTIONS);
        var logger = new LogRecorder();

        await RunAsync(plugin, settings: SETTINGS, logger: logger);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.Lines.Count(line => line.Contains("[Tool plugin]")), Is.EqualTo(ToolPluginLimits.MAX_LOG_LINES_PER_CALL));
            Assert.That(logger.Lines, Has.One.Contain($"DroppedLines={100 + 1 - ToolPluginLimits.MAX_LOG_LINES_PER_CALL}"), "The rest is reported once, at the end of the call.");
            Assert.That(logger.Lines, Has.None.Contain(SECRET));
        }
    }

    [Test]
    public async Task ALogLineOfAPluginStaysOneShortLine()
    {
        var plugin = await LoadAsync("""
            ctx.log.info("First line\n[Lua] [Tool plugin] [Other] forged\r\nlast line")
            error(string.rep("ä", 5000) .. "\nAI Studio: forged")
            """);
        var logger = new LogRecorder();

        Assert.That(async () => await RunAsync(plugin, logger: logger), Throws.TypeOf<ToolPluginExecutionException>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.Lines, Has.Some.Contain("First line [Lua] [Tool plugin] [Other] forged last line"));
            Assert.That(logger.Lines, Has.None.Contain("\n").And.None.Contain("\r"), "A line break would let the plugin write a line which looks as if AI Studio wrote it.");
            Assert.That(logger.Lines.Single(line => line.Contains("A tool plugin failed.")).Length, Is.LessThan(ToolPluginLimits.MAX_LOG_LINE_LENGTH + 200), "The reason is shortened.");
        }
    }

    #endregion

    [Test]
    public async Task ALoopWhichNeverEndsIsStopped()
    {
        var plugin = await LoadAsync("while true do end");

        //
        // The loop runs on its own, and when the runtime ignores the token, it outlives this test.
        // It therefore gets the token alone, never the source, which is disposed at the end:
        //
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var token = timeout.Token;
        var running = RunAsync(plugin, token: token);

        var finishedInTime = await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(10))) == running;

        Assert.That(finishedInTime, Is.True, "The call kept running although its token was cancelled.");
        Assert.That(async () => await running, Throws.InstanceOf<OperationCanceledException>(), "Only a cancellation tells the executor that the time of the tool is up.");
    }

    /// <summary>
    /// Loads a plugin with the single tool run.
    /// </summary>
    /// <param name="execute">The body of the Execute function of run, which sees args and ctx.</param>
    /// <param name="parameters">The Lua table of the parameters of run, or nil for none.</param>
    /// <param name="connections">The Lua code which declares the connections of the plugin, if any.</param>
    private static async Task<PluginTools> LoadAsync(string execute, string parameters = "nil", string connections = "")
    {
        var code = $$"""
            ID = "6d2f9a41-8c3e-4b7d-a5f1-0e9c2b4d6a83"
            NAME = "Runtime tests"
            DESCRIPTION = "A tool plugin for the tests of the runtime."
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
            {{connections}}
            COLLECTIONS = {
                all = { Name = "All", Description = "All tools.", DescriptionForLLM = "All tools.", Tools = { "run" } },
            }
            TOOLS = {
                run = {
                    Title = "Run", Description = "Runs the test.", DescriptionForLLM = "Runs the test.",
                    Confirmation = "The AI wants to run the test.", Effect = "READ",
                    Parameters = {{parameters}},
                    Execute = function(args, ctx)
            {{execute}}
                    end,
                },
            }
            """;

        var plugin = await PluginFactory.Load(null, code);
        Assert.That(plugin, Is.TypeOf<PluginTools>());
        Assert.That(plugin.IsValid, Is.True, string.Join(" ", plugin.Issues));
        return (PluginTools)plugin;
    }

    private static async Task<ToolExecutionResult> RunAsync(PluginTools plugin, string arguments = "{}", IReadOnlyDictionary<string, string>? settings = null, ILogger<ToolPluginRuntime>? logger = null, CancellationToken token = default)
    {
        var tool = plugin.Manifest.Tools.Single();
        var scope = ToolPluginCallScope.Create(plugin.Name, plugin.Manifest, tool, settings ?? new Dictionary<string, string>(), "call-1", "en-US", token);
        using var document = JsonDocument.Parse(arguments);
        var runtime = new ToolPluginRuntime(new ToolPluginCapabilities([]), logger ?? NullLogger<ToolPluginRuntime>.Instance);
        return await runtime.ExecuteAsync(plugin.Snapshot, document.RootElement.Clone(), scope);
    }

    /// <summary>
    /// Keeps every line the runtime and the plugins write into the log.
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