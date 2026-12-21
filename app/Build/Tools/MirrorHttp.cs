namespace Build.Tools;

/// <summary>
/// The HTTP client of the command mirror-release, for GitHub, both mirrors, and the final check.
/// </summary>
/// <remarks>
/// Without a handler of its own, HttpClient waits for a connection without any limit, see Pdfium.cs. The handler
/// limits each connection attempt, the TLS handshake included. The client itself sets no timeout, since a download
/// or an upload of a large file takes minutes; each request brings its own time budget instead, through a
/// CancellationTokenSource. GitHub refuses requests without a User-Agent, so every request carries one.
/// </remarks>
public static class MirrorHttp
{
    /// <summary>
    /// How long a connection attempt may take, the TLS handshake included.
    /// </summary>
    public static readonly TimeSpan CONNECT_TIMEOUT = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a server may take to answer a request, before the content of the answer arrives.
    /// </summary>
    public static readonly TimeSpan RESPONSE_TIMEOUT = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The client for all requests of the command.
    /// </summary>
    public static readonly HttpClient CLIENT = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = CONNECT_TIMEOUT })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("MindWork-AI-Studio-Build-Script");
        return client;
    }
}