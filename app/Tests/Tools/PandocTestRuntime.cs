using System.Net;
using System.Text.Json;

using AIStudio.Tools;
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
    /// <summary>
    /// Creates the runtime of a computer without Pandoc.
    /// </summary>
    /// <remarks>
    /// A file which nobody can run stands in for the missing Pandoc, so that this holds on a computer which has one as well.
    /// </remarks>
    /// <param name="dataDirectory">An existing folder for the data of the test.</param>
    /// <returns>The runtime.</returns>
    public static PandocTestRuntime WithoutPandoc(string dataDirectory)
    {
        var pandocFolder = Directory.CreateDirectory(Path.Join(dataDirectory, "pandoc")).FullName;
        File.WriteAllText(Path.Join(pandocFolder, PandocProcessBuilder.PandocExecutableName), string.Empty);
        return new PandocTestRuntime(dataDirectory);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(request.RequestUri!.AbsolutePath switch
    {
        "/system/directories/data" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(dataDirectory ?? TestHost.DATA_DIRECTORY) },
        "/system/runtime/info" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new RuntimeInfoResponse(string.Empty, string.Empty, default, default, null), RustService.JSON_OPTIONS)) },
        _ => new HttpResponseMessage(HttpStatusCode.NotFound),
    });
}