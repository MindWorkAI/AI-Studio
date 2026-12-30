using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// What the tests of numerical results of linear_algebra share: a runtime with prepared answers, a place for stored results, and the tool.
/// </summary>
/// <remarks>
/// The runtime itself tests the computation, see runtime/linear-algebra.
/// </remarks>
public abstract class NumericalToolTestBase
{
    protected const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private protected FakeRuntime Runtime { get; private set; } = null!;

    private protected RustService RustService { get; private set; } = null!;

    private protected TemporaryResultPlace Place { get; private set; } = null!;

    private protected PromptInjectionGuardService Guard { get; private set; } = null!;

    private protected LinearAlgebraTool Tool { get; private set; } = null!;

    [SetUp]
    public void Prepare()
    {
        this.Runtime = new(SUSPICIOUS_PASSAGE);
        this.RustService = new(this.Runtime);
        this.RustService.SetLogger(NullLogger<RustService>.Instance);
        this.Place = new();
        this.Guard = new(this.RustService, new(NullLogger<SettingsManager>.Instance, this.RustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        this.Tool = new(SERVICE, this.RustService, this.Guard, NullLogger<LinearAlgebraTool>.Instance);
    }

    [TearDown]
    public void CleanUp()
    {
        this.Place.Dispose();
        this.RustService.Dispose();
        this.Runtime.Dispose();
    }

    protected static string Json(string operation, string matrix, string vectors = "[]") => $$"""{"operation":"{{operation}}","vectors":{{vectors}},"matrix":{{matrix}}}""";

    protected static string Diagonal(int size, string entry) => $"[{string.Join(',', Enumerable.Range(0, size).Select(row => $"[{string.Join(',', Enumerable.Range(0, size).Select(column => row == column ? $"\"{entry}\"" : "\"0\""))}]"))}]";

    protected static string Dense(int size, string entry) => $"[{string.Join(',', Enumerable.Repeat($"[{string.Join(',', Enumerable.Repeat($"\"{entry}\"", size))}]", size))}]";

    protected static string[] Issues(JsonObject result) => [..result["issues"]?.AsArray().Select(issue => issue!.GetValue<string>()) ?? []];

    private protected ToolExecutionContext Context(IToolImplementation implementation, bool isStored = true) => new()
    {
        Definition = implementation.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        SettingsManager = new(NullLogger<SettingsManager>.Instance, this.RustService),
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        ToolCallId = "call-1",
        CalculationResults = isStored ? this.Place.Store : null,
    };

    private protected async Task<JsonObject> RunAsync(string operation, string matrix, string vectors = "[]", bool isStored = true)
    {
        var result = await this.Tool.ExecuteAsync(DescribedToolCall.Arguments(Json(operation, matrix, vectors)), this.Context(this.Tool, isStored));
        this.Place.Results.AddRange(result.StoredResults);
        return (JsonObject)result.JsonContent!;
    }

    private protected async Task<string> RefusalAsync(string operation, string matrix, string vectors = "[]") => (await Assert.ThrowsAsync<MathComputationException>(() => this.RunAsync(operation, matrix, vectors)))!.Message;
}