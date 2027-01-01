using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Provider.SelfHosted;
using AIStudio.Settings;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Plays a self-hosted provider on this computer, which streams the answers a test tells it to.
/// </summary>
/// <remarks>
/// An AI operation creates its provider itself, so a test can only play the other end of the line. The answers take the
/// whole way through the app: the reader of the stream, the message, and the base of the AI operations.
/// </remarks>
internal sealed class ScriptedChatServer : IAsyncDisposable
{
    private const string MODEL_ID = "test-model";

    private readonly ConcurrentQueue<IResult> answers = new();
    private readonly ConcurrentQueue<string> requestBodies = new();
    private readonly WebApplication app;
    private int requestCount;

    private ScriptedChatServer()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        this.app = builder.Build();
        this.app.MapGet("/v1/models", () => Results.Text(JsonSerializer.Serialize(new { @object = "list", data = new[] { new { id = MODEL_ID, @object = "model" } } }), "application/json"));
        this.app.MapPost("/v1/chat/completions", async (HttpRequest request) =>
        {
            using var body = new StreamReader(request.Body);
            this.requestBodies.Enqueue(await body.ReadToEndAsync());
            Interlocked.Increment(ref this.requestCount);
            return this.answers.TryDequeue(out var answer) ? answer : Results.NotFound();
        });
    }

    /// <summary>
    /// Where the server listens, without a path.
    /// </summary>
    public string Address => this.app.Urls.Single();

    /// <summary>
    /// How many chat requests arrived.
    /// </summary>
    public int RequestCount => Volatile.Read(ref this.requestCount);

    /// <summary>
    /// What the chat requests said, in the order they arrived.
    /// </summary>
    public IReadOnlyList<string> RequestBodies => [..this.requestBodies];

    public static async Task<ScriptedChatServer> StartAsync()
    {
        var server = new ScriptedChatServer();
        await server.app.StartAsync();
        return server;
    }

    /// <summary>
    /// Prepares the answer to the next chat request.
    /// </summary>
    /// <param name="text">The text of the answer, which may be empty.</param>
    /// <param name="finishReason">Why the answer ends, as the provider names it.</param>
    public void Answers(string text, string finishReason = "stop")
    {
        var stream = new StringBuilder();
        if (text.Length > 0)
            stream.Append(LineOf(text, null));

        stream.Append(LineOf(string.Empty, finishReason));
        stream.Append("data: [DONE]\n\n");
        this.answers.Enqueue(Results.Text(stream.ToString(), "text/event-stream"));
    }

    /// <summary>
    /// Refuses the next chat request, so that the provider throws a ProviderRequestException at once.
    /// </summary>
    /// <param name="message">What the server says about it. It has to read like the refusal of a model which cannot call tools.</param>
    public void Refuses(string message) => this.Fails(StatusCodes.Status400BadRequest, message);

    /// <summary>
    /// Answers the next chat request with an error.
    /// </summary>
    /// <param name="statusCode">The status of the answer.</param>
    /// <param name="message">What the server says about it; null for an answer without a body.</param>
    /// <param name="headers">Further headers of the answer.</param>
    public void Fails(int statusCode, string? message = null, params KeyValuePair<string, string>[] headers) => this.answers.Enqueue(new ScriptedFailure(statusCode, message, headers));

    /// <summary>
    /// Begins to answer the next chat request and breaks the connection off in the middle of it.
    /// </summary>
    /// <param name="text">The text which still arrives.</param>
    public void BreaksOff(string text) => this.answers.Enqueue(Results.Stream(async stream =>
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(LineOf(text, null)));
        await stream.FlushAsync();

        // The server then closes the connection without the end of the answer, and everything before that still arrives:
        throw new IOException("The connection breaks off.");
    }, "text/event-stream"));

    /// <summary>
    /// Takes the next chat request and never answers it.
    /// </summary>
    public void KeepsSilent() => this.answers.Enqueue(new ScriptedSilence());

    /// <summary>
    /// The provider settings which lead to this server.
    /// </summary>
    /// <param name="contextWindowTokens">The context window of the model, or null when nobody knows it.</param>
    public AIStudio.Settings.Provider CreateProviderSettings(int? contextWindowTokens = null) => new(1, Guid.NewGuid().ToString(), "Scripted", LLMProviders.SELF_HOSTED, new(MODEL_ID, null), IsSelfHosted: true, Hostname: this.Address, Host: Host.VLLM)
    {
        CapabilityOverrides = new ProviderCapabilityOverrides { ContextWindowTokens = contextWindowTokens },
    };

    public ValueTask DisposeAsync() => this.app.DisposeAsync();

    private static string LineOf(string text, string? finishReason) =>
        $"data: {JsonSerializer.Serialize(new { id = "answer", @object = "chat.completion.chunk", created = 0, model = MODEL_ID, choices = new[] { new { index = 0, delta = new { content = text }, finish_reason = finishReason } } })}\n\n";
}