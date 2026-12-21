namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// A picture in a file of its own below the data directory, ready to be placed on a slide.
/// </summary>
/// <param name="FilePath">The file which holds the encoded image.</param>
/// <param name="ContentType">The MIME type of the encoded image, e.g., "image/png".</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="IsIcon">Whether the picture is an icon of a picture library, which is never cropped.</param>
internal sealed record StagedPicture(string FilePath, string ContentType, int Width, int Height, bool IsIcon);