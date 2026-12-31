using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using AIStudio.Tools.Web;
using HtmlAgilityPack;
using ReverseMarkdown;

namespace AIStudio.Tools;

public sealed class HTMLParser
{
    /// <summary>
    /// What AI Studio calls itself when it loads something from the web. Many servers refuse a request without a name.
    /// </summary>
    public const string USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) MindWorkAIStudio/1.0";
    private const int MAX_REDIRECTS = 10;
    private const int DEFAULT_MAX_RESPONSE_BYTES = 5 * 1024 * 1024;

    /// <summary>
    /// The one converter every HTML to Markdown conversion runs through.
    /// </summary>
    /// <remarks>
    /// Since version 6, ReverseMarkdown keeps the state of a conversion inside that conversion and
    /// documents its converter as safe for concurrent use. A web search converts up to four pages at
    /// the same time, and HTMLParserConcurrencyTests checks that they stay apart. Up to version 5, a
    /// converter tracked the ancestors of the node it was at in state of its own, and conversions
    /// sharing one tore each other's lists apart, which is why there used to be a pool of them.<br/><br/>
    /// Built from a configuration alone, the converter takes its built-in readers and needs no
    /// reflection, so a trimmed build keeps everything it uses, see MarkdownChecks of the trim smoke test.
    /// </remarks>
    private static readonly Converter CONVERTER = new(new Config
    {
        Tags = { Unknown = Config.UnknownTagsOption.Bypass },
        Formatting = { RemoveComments = true },
        Links = { SmartHref = true },
    });

    /// <summary>
    /// Loads a web page.
    /// </summary>
    /// <remarks>
    /// Callers go through the web page retrieval service rather than here: it decides which
    /// targets and which content types are acceptable, and extracts the readable content. This
    /// method only performs the request, and the validation it applies is the validation its
    /// caller hands in.<br/><br/>
    /// The media type is validated once the headers have arrived and before the body is read.
    /// A PDF of 30 MB is then refused for being a PDF, instead of being downloaded up to the
    /// size limit first and refused for its size.<br/><br/>
    /// A caller which reads documents names a file for the body through documentDownload. It is
    /// asked once the headers of the final response have arrived; when it names a file, the body
    /// streams there instead of into memory, and validateMediaType is not asked. The file belongs
    /// to the caller from the moment it was named, whether the download completes or not.<br/><br/>
    /// The timeout covers the redirects and the headers of every response. A document whose download names a longest
    /// pause, see HTMLParserDocumentDownload.MaxPause, is then downloaded as long as its data keeps arriving: a large
    /// document from a slow server would otherwise fail although nothing went wrong, while its size limit and the
    /// cancellation of the caller still end the download.<br/><br/>
    /// With onlyHeaders, every request is an HTTP HEAD, and the page comes without its body.
    /// </remarks>
    public async Task<HTMLParserWebPage> LoadWebPageAsync(Uri url, int timeoutSeconds = 30,
        Func<Uri, CancellationToken, Task<IReadOnlyList<IPAddress>>>? resolveUrlAddressesAsync = null,
        int maxResponseBytes = DEFAULT_MAX_RESPONSE_BYTES, ExternalWebAuthenticationMode authenticationMode = ExternalWebAuthenticationMode.NONE,
        ExternalHttpTrustPolicy trustPolicy = ExternalHttpTrustPolicy.ALLOW_CUSTOM_ROOTS_WHEN_HOST_WHITELISTED,
        Func<Uri, IReadOnlyList<IPAddress>, bool>? shouldUseDefaultCredentials = null, Action<string>? validateMediaType = null,
        HTMLParserDocumentDownload? documentDownload = null, bool onlyHeaders = false, CancellationToken token = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var cookieContainer = new CookieContainer();

        var currentUrl = url;
        for (var redirectCount = 0; redirectCount <= MAX_REDIRECTS; redirectCount++)
        {
            ValidateHttpOrHttpsUrl(currentUrl);
            var resolvedAddresses = resolveUrlAddressesAsync is null
                ? null
                : await resolveUrlAddressesAsync(currentUrl, timeoutCts.Token);
            var useDefaultCredentials = authenticationMode is ExternalWebAuthenticationMode.OS_DEFAULT_CREDENTIALS &&
                                        resolvedAddresses is not null &&
                                        shouldUseDefaultCredentials?.Invoke(currentUrl, resolvedAddresses) is true;
            using var handler = CreateHandler(currentUrl, resolvedAddresses, useDefaultCredentials, trustPolicy, cookieContainer);
            
            //
            // One client per redirect step, against the usual advice to keep them long-lived:
            // every step carries its own handler, and that handler is what makes this request
            // safe. It pins the connection to the IP addresses vetted for this exact URL, decides
            // whether the user's OS credentials may be sent, and applies the trust policy for this
            // host. A shared or pooled client would carry one of those decisions into a request it
            // was never made for. Socket exhaustion is not a concern here either: these requests
            // happen at human pace, one per web search result.
            //
            // ReSharper disable ShortLivedHttpClient
            using var httpClient = new HttpClient(handler);
            // ReSharper restore ShortLivedHttpClient

            // Set after the using declaration, so a throwing assignment still disposes the client.
            // The timeout is the caller's linked token instead, which also covers the redirects:
            httpClient.Timeout = Timeout.InfiniteTimeSpan;

            using var request = CreateRequest(currentUrl, onlyHeaders ? HttpMethod.Head : HttpMethod.Get);
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (IsRedirect(response.StatusCode))
            {
                if (response.Headers.Location is null)
                    throw new HttpRequestException($"The server returned a redirect without a Location header for '{currentUrl}'.", null, response.StatusCode);

                currentUrl = response.Headers.Location.IsAbsoluteUri
                    ? response.Headers.Location
                    : new Uri(currentUrl, response.Headers.Location);

                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                var reasonPhrase = string.IsNullOrWhiteSpace(response.ReasonPhrase) ? "Unknown" : response.ReasonPhrase;
                throw new HttpErrorResponseException($"The server returned HTTP {statusCode} ({reasonPhrase}) for '{currentUrl}'.", response.StatusCode, response.Headers.RetryAfter);
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            var finalUrl = response.RequestMessage?.RequestUri ?? currentUrl;
            if (documentDownload?.ChooseFile(mediaType, finalUrl) is { } documentPath)
            {
                // From here on, only a pause in the data ends the download, besides its size limit and the caller:
                if (documentDownload.MaxPause is not null)
                    timeoutCts.CancelAfter(Timeout.InfiniteTimeSpan);

                await HttpContentReader.CopyToFileWithLimitAsync(response.Content, documentPath, documentDownload.MaxBytes, documentDownload.MaxPause, timeoutCts.Token);
                return new HTMLParserWebPage
                {
                    RequestedUrl = url,
                    FinalUrl = finalUrl,
                    ContentType = mediaType,
                    Body = string.Empty,
                    DocumentPath = documentPath,
                    FileName = GetFileName(response.Content.Headers.ContentDisposition),
                };
            }

            validateMediaType?.Invoke(mediaType);

            // The headers may name the size of a body which never comes, so nothing is measured against the limit then:
            var body = onlyHeaders ? string.Empty : await HttpContentReader.ReadAsStringWithLimitAsync(response.Content, maxResponseBytes, timeoutCts.Token);
            return new HTMLParserWebPage
            {
                RequestedUrl = url,
                FinalUrl = finalUrl,
                ContentType = mediaType,
                Body = body,
            };
        }

        throw new HttpRequestException($"The server returned more than {MAX_REDIRECTS} redirects for '{url}'.");
    }

    private static SocketsHttpHandler CreateHandler(
        Uri url,
        IReadOnlyList<IPAddress>? resolvedAddresses,
        bool useDefaultCredentials,
        ExternalHttpTrustPolicy trustPolicy,
        CookieContainer cookieContainer)
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            AllowAutoRedirect = false,
            UseCookies = true,
            CookieContainer = cookieContainer,
        };
        ExternalHttpClientTimeout.ConfigureSocketsHttpHandler(handler, url.Host, trustPolicy);

        if (useDefaultCredentials)
            handler.Credentials = CreateDefaultCredentialCache(url);

        if (resolvedAddresses is not null)
        {
            // The callback binds the request to a vetted target IP; a proxy would change the endpoint being connected to.
            handler.UseProxy = false;
            handler.ConnectCallback = (context, connectionToken) => ConnectToResolvedAddressAsync(context, resolvedAddresses, connectionToken);
        }

        return handler;
    }

    private static CredentialCache CreateDefaultCredentialCache(Uri url)
    {
        var credentialCache = new CredentialCache();
        var uriPrefix = new UriBuilder(url.Scheme, url.Host, url.Port).Uri;
        credentialCache.Add(uriPrefix, "Negotiate", CredentialCache.DefaultNetworkCredentials);
        credentialCache.Add(uriPrefix, "NTLM", CredentialCache.DefaultNetworkCredentials);
        credentialCache.Add(uriPrefix, "Kerberos", CredentialCache.DefaultNetworkCredentials);
        return credentialCache;
    }

    private static void ValidateHttpOrHttpsUrl(Uri url)
    {
        if (url.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
            url.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return;

        throw new HttpRequestException($"Unsupported URL scheme '{url.Scheme}' for '{url}'.");
    }

    private static async ValueTask<Stream> ConnectToResolvedAddressAsync(
        SocketsHttpConnectionContext context,
        IReadOnlyList<IPAddress> addresses,
        CancellationToken token)
    {
        var requestUri = context.InitialRequestMessage.RequestUri ??
                         throw new HttpRequestException("The HTTP request did not contain a target URL.");

        if (addresses.Count == 0)
            throw new HttpRequestException($"The host '{requestUri.Host}' did not resolve to an IP address.");

        List<SocketException> connectionErrors = [];
        foreach (var address in addresses.Distinct())
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };

            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException exception)
            {
                connectionErrors.Add(exception);
                socket.Dispose();
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        Exception innerException = connectionErrors.Count == 1
            ? connectionErrors[0]
            : new AggregateException(connectionErrors);
        throw new HttpRequestException($"Could not connect to a validated address for '{requestUri.Host}'.", innerException);
    }

    private static HttpRequestMessage CreateRequest(Uri url, HttpMethod method)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("User-Agent", USER_AGENT);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xhtml+xml"));

        // What a browser asks for, too. A server offering a page still sends the page, while an
        // API that negotiates strictly answers with its JSON instead of refusing with a 406:
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml", 0.9));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*", 0.8));
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en-US"));
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en", 0.9));
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("deflate"));
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));
        request.Headers.TryAddWithoutValidation("Upgrade-Insecure-Requests", "1");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", "none");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Mode", "navigate");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Dest", "document");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-User", "?1");
        return request;
    }

    private static bool IsRedirect(HttpStatusCode statusCode) => (int)statusCode is >= 300 and <= 399;

    private static string? GetFileName(ContentDispositionHeaderValue? contentDisposition)
    {
        var fileName = contentDisposition?.FileNameStar ?? contentDisposition?.FileName;
        fileName = fileName?.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(fileName) ? null : Path.GetFileName(fileName);
    }



    public static string ExtractTitle(HtmlDocument document)
    {
        // HtmlAgilityPack annotates SelectSingleNode as never returning null, but a page without a
        // title element makes it do exactly that:
        // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
        var title = document.DocumentNode.SelectSingleNode("//title")?.InnerText.Trim();
        return WebUtility.HtmlDecode(title ?? string.Empty).Trim();
    }

    /// <summary>
    /// Converts HTML content to the Markdown format.
    /// </summary>
    /// <remarks>
    /// A formula is LaTeX in a span with the class math, see WebPageFormulas. It stands between dollar signs in the
    /// Markdown.
    /// </remarks>
    /// <param name="html">The HTML content to parse.</param>
    /// <returns>The converted Markdown content.</returns>
    public static string ParseToMarkdown(string html)
    {
        var document = CONVERTER.Parse(html);
        MarkdownFormulas.WriteBetweenDollarSigns(document);
        return CONVERTER.Render(document);
    }
}