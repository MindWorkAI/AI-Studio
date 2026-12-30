using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

using AIStudio.Tools.Web;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Loads the images of a mail which lie on web servers.
/// </summary>
/// <remarks>
/// Whoever runs such a server learns that somebody opened the mail, so nothing here runs before the
/// user asks for these images. The window of the app may load nothing from the web, see
/// AppContentSecurityMiddleware, so AI Studio loads the images itself, without cookies and without
/// telling where they are shown.<br/><br/>
/// The sender chose the addresses, so they may only lead to public servers, also after a redirect:
/// otherwise, a stranger could have AI Studio send requests into the network of the user.
/// </remarks>
/// <param name="htmlParser">Performs the requests.</param>
/// <param name="logger">Hears how many images arrived, but never from where.</param>
public sealed class MailWebImages(HTMLParser htmlParser, ILogger<MailWebImages> logger)
{
    private const int MAX_IMAGES_AT_ONCE = 4;

    private static readonly WebPageRetrievalOptions PUBLIC_SERVERS_ONLY = new() { TimeoutSeconds = 20, PublicTargetsOnly = true };

    /// <summary>
    /// How long further images may begin to load, since a mail may name hundreds of them on servers which do not answer.
    /// </summary>
    internal TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(40);

    /// <summary>
    /// Checks where an address leads, before AI Studio connects to it. Only tests replace it, since their server is no public one.
    /// </summary>
    internal Func<Uri, CancellationToken, Task<IReadOnlyList<IPAddress>>> ResolveAddressesAsync { get; init; } = ResolvePublicAddressesAsync;

    /// <summary>
    /// Loads the images which are still missing.
    /// </summary>
    /// <remarks>
    /// Not every image may be there afterward, cf. MailImages.GetMissing: a server may not answer, and the time is limited.
    /// </remarks>
    /// <param name="images">The images of the mail. The loaded ones go into it.</param>
    /// <param name="token">Tells that the user closed the viewer.</param>
    /// <exception cref="OperationCanceledException">The user closed the viewer.</exception>
    public async Task LoadAsync(MailImages images, CancellationToken token)
    {
        var startTime = Stopwatch.GetTimestamp();
        var failures = new ConcurrentQueue<string>();
        var missingImages = images.GetMissing(MailImageKind.WEB);
        await Parallel.ForEachAsync(missingImages, new ParallelOptions { MaxDegreeOfParallelism = MAX_IMAGES_AT_ONCE, CancellationToken = token }, async (image, imageToken) =>
        {
            if (!images.HasRoomFor(1))
                images.Reject(image, MailImageIssue.TOO_LARGE);
            else if (Stopwatch.GetElapsedTime(startTime) < this.TimeLimit && await this.TryLoadAsync(images, image, imageToken) is { } failure)
                failures.Enqueue(failure);
        });

        var reasons = failures.CountBy(failure => failure).OrderByDescending(reason => reason.Value).Select(reason => $"{reason.Key} ({reason.Value})");
        logger.LogInformation("Asked for {ImageCount} images of a mail on web servers. Still missing: {MissingCount}. Failures: [{Reasons}]", missingImages.Count, images.GetMissing(MailImageKind.WEB).Count, string.Join(", ", reasons));
    }

    internal static Task<IReadOnlyList<IPAddress>> ResolvePublicAddressesAsync(Uri address, CancellationToken token) => WebTargetGuard.ResolveValidatedUrlAddressesAsync(address, PUBLIC_SERVERS_ONLY, token);

    /// <summary>
    /// Loads one image.
    /// </summary>
    /// <returns>A code for what went wrong when the image is still missing, otherwise null.</returns>
    private async Task<string?> TryLoadAsync(MailImages images, MailImageReference image, CancellationToken token)
    {
        var path = WebDocumentFiles.CreatePath();
        try
        {
            await htmlParser.LoadWebPageAsync(
                new Uri(image.Source),
                PUBLIC_SERVERS_ONLY.TimeoutSeconds,
                this.ResolveAddressesAsync,

                // Many servers name a wrong type for their images, so only the content decides what it is, cf. RasterImageSignature:
                documentDownload: new HTMLParserDocumentDownload((_, _) => path, MailImages.MAX_IMAGE_BYTES),
                token: token);

            images.Add(image, await File.ReadAllBytesAsync(path, token));
            return null;
        }
        catch (WebPageAccessBlockedException)
        {
            images.Reject(image, MailImageIssue.INTERNAL_SERVER);
            return null;
        }
        catch (WebDocumentUnreadableException)
        {
            images.Reject(image, MailImageIssue.TOO_LARGE);
            return null;
        }
        catch (Exception exception) when (!token.IsCancellationRequested && exception is HttpRequestException or WebPageUnreachableException or IOException or UriFormatException or OperationCanceledException)
        {
            // The messages name the address, so they stay out of the log:
            return exception switch
            {
                HttpRequestException { StatusCode: { } statusCode } => $"HTTP {(int)statusCode}",
                HttpRequestException requestException => requestException.HttpRequestError.ToString(),
                OperationCanceledException => "Timeout",

                _ => exception.GetType().Name,
            };
        }
        finally
        {
            WebDocumentFiles.Delete(path, logger);
        }
    }
}