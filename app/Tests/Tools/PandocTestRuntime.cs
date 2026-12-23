using System.Net;
using System.Text.Json;

using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Answers what an export through Pandoc asks the runtime.
/// </summary>
/// <param name="dataDirectory">The data directory, whose Pandoc comes first; null for one which holds no Pandoc, so
/// that a test uses the one of the system.</param>
internal sealed class PandocTestRuntime(string? dataDirectory = null) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(request.RequestUri!.AbsolutePath switch
    {
        "/system/directories/data" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(dataDirectory ?? TestHost.DATA_DIRECTORY) },
        "/system/runtime/info" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new RuntimeInfoResponse(string.Empty, string.Empty, default, default, null), RustService.JSON_OPTIONS)) },
        _ => new HttpResponseMessage(HttpStatusCode.NotFound),
    });
}