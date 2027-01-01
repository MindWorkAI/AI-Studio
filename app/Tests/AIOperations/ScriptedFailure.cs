using System.Text.Json;

using Microsoft.AspNetCore.Http;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// The error with which a provider answers a request, see ScriptedChatServer.
/// </summary>
/// <param name="statusCode">The status of the answer.</param>
/// <param name="message">What the provider says about it, in the form of OpenAI; null for an answer without a body.</param>
/// <param name="headers">Further headers of the answer.</param>
internal sealed class ScriptedFailure(int statusCode, string? message, IReadOnlyList<KeyValuePair<string, string>> headers) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = statusCode;
        foreach (var (name, value) in headers)
            httpContext.Response.Headers[name] = value;

        if (message is null)
            return Task.CompletedTask;

        httpContext.Response.ContentType = "application/json";
        return httpContext.Response.WriteAsync(JsonSerializer.Serialize(new { error = new { message } }));
    }
}