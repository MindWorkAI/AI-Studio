namespace AIStudio.Tools;

/// <summary>
/// How HTMLParser downloads a body which its caller reads as a document.
/// </summary>
/// <param name="ChooseFile">Gets the media type and the address of the final response, and returns the file to stream the body into, or null to read it as text.</param>
/// <param name="MaxBytes">The largest body which is downloaded.</param>
/// <param name="MaxPause">The longest pause in the data of the body before the download stops, or null to download the body within the timeout of the request, as a page.</param>
public sealed record HTMLParserDocumentDownload(Func<string, Uri, string?> ChooseFile, long MaxBytes, TimeSpan? MaxPause = null);