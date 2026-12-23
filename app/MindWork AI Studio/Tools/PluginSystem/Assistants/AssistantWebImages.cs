using AIStudio.Chat;
using AIStudio.Tools.Web;

namespace AIStudio.Tools.PluginSystem.Assistants;

/// <summary>
/// Loads the pictures which assistant plugins show from the web.
/// </summary>
/// <remarks>
/// The window of the app may load nothing from the web, see AppContentSecurityMiddleware. The address of such a picture
/// stands in the plugin, which somebody approved or checked, so AI Studio loads the picture itself and embeds it.
/// </remarks>
public static class AssistantWebImages
{
    private const string IMAGE_MEDIA_TYPES = "image/";

    /// <summary>
    /// Loads a picture from the web.
    /// </summary>
    /// <param name="address">The address of the picture.</param>
    /// <param name="logger">Hears why a picture is missing.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The picture as a data URI, or an empty string when there is none.</returns>
    public static async Task<string> LoadAsync(Uri address, ILogger logger, CancellationToken token)
    {
        // Neither the query nor the user information goes into the log, since both may hold a secret:
        var loggedAddress = $"{address.Scheme}://{address.Authority}{address.AbsolutePath}";
        try
        {
            using var httpClient = ExternalHttpClientTimeout.CreateHttpClient(ExternalHttpTrustPolicy.ALLOW_CUSTOM_ROOTS_WHEN_HOST_WHITELISTED);
            using var timeoutTokenSource = ExternalHttpClientTimeout.CreateTimeoutTokenSource(token);
            using var request = new HttpRequestMessage(HttpMethod.Get, address);

            // Some servers refuse a request which does not say where it comes from:
            request.Headers.TryAddWithoutValidation("User-Agent", HTMLParser.USER_AGENT);

            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutTokenSource.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The picture '{Address}' of an assistant plugin is missing: the server answered with HTTP status {StatusCode}.", loggedAddress, (int)response.StatusCode);
                return string.Empty;
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType?.StartsWith(IMAGE_MEDIA_TYPES, StringComparison.OrdinalIgnoreCase) is not true)
            {
                logger.LogWarning("The picture '{Address}' of an assistant plugin is missing: the server sent '{MediaType}' instead of an image.", loggedAddress, mediaType);
                return string.Empty;
            }

            var picture = await HttpContentReader.ReadAsBytesWithLimitAsync(response.Content, ImageSourceExtensions.MAX_IMAGE_SIZE_BYTES, timeoutTokenSource.Token);
            return $"data:{mediaType};base64,{Convert.ToBase64String(picture)}";
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return string.Empty;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            logger.LogWarning(exception, "The picture '{Address}' of an assistant plugin is missing: AI Studio could not load it.", loggedAddress);
            return string.Empty;
        }
    }
}