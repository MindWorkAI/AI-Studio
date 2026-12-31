using System.Net;
using System.Text;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Plays the servers of arXiv, so that no test asks the real ones.
/// </summary>
/// <param name="answer">Answers a request.</param>
internal sealed class FakeArxivServer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    private readonly List<Uri> requests = [];

    /// <summary>
    /// The addresses which were asked for, in order.
    /// </summary>
    public IReadOnlyList<Uri> Requests => this.requests;

    /// <summary>
    /// A server which answers every request alike.
    /// </summary>
    public static FakeArxivServer Answering(string body, HttpStatusCode statusCode = HttpStatusCode.OK) => new(_ => CreateAnswer(body, statusCode));

    /// <summary>
    /// Creates an answer of the API.
    /// </summary>
    public static HttpResponseMessage CreateAnswer(string body, HttpStatusCode statusCode = HttpStatusCode.OK) => new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/atom+xml") };

    /// <summary>
    /// Creates a connection to this server. The client may be disposed, the server stays.
    /// </summary>
    public HttpClient CreateHttpClient() => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.requests.Add(request.RequestUri!);
        return Task.FromResult(answer(request));
    }
}