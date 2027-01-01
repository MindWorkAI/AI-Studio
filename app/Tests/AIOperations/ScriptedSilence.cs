using Microsoft.AspNetCore.Http;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// A provider which takes a request and never answers it, see ScriptedChatServer.
/// </summary>
internal sealed class ScriptedSilence : IResult
{
    public Task ExecuteAsync(HttpContext httpContext) => Task.Delay(Timeout.InfiniteTimeSpan, httpContext.RequestAborted);
}