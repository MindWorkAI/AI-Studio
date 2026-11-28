using System.Diagnostics.CodeAnalysis;

using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml.Packaging;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// The pictures a slide deck refers to, each in a file of its own below the data directory, as far as they could be loaded.
/// </summary>
/// <remarks>
/// A photo takes megabytes, and a deck may show dozens of them. So each picture goes into a StagedDocument right after it
/// was loaded, and only one of them is in memory at a time. The writer places a picture into an image part by name only,
/// and the PackageSkeleton of the template takes it from its file when it writes the presentation. Disposing removes the
/// files.
/// </remarks>
internal sealed class StagedPictures : IDisposable
{
    /// <summary>
    /// The picture formats PowerPoint shows everywhere, with the extensions of their files. WebP, for instance, only newer
    /// versions do.
    /// </summary>
    private static readonly Dictionary<string, string> SUPPORTED_PICTURE_TYPES = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = ".png",
        ["image/jpeg"] = ".jpg",
        ["image/gif"] = ".gif",
        ["image/bmp"] = ".bmp",
        ["image/tiff"] = ".tiff",
    };

    private readonly Dictionary<int, StagedPicture> pictures = new();
    private readonly List<StagedDocument> files = [];
    private readonly List<int> skipped = [];
    private readonly Dictionary<string, string> partFiles = new(StringComparer.OrdinalIgnoreCase);

    private StagedPictures()
    {
    }

    /// <summary>
    /// The numbers of the pictures which cannot be read, or which come in a format PowerPoint does not show.
    /// </summary>
    public IReadOnlyList<int> Skipped => this.skipped;

    /// <summary>
    /// The files of the image parts the pictures were placed into, by the names of their entries, see
    /// PackageSkeleton.EntryNameOf. A picture placed twice, such as an icon, has one file for both parts.
    /// </summary>
    public IReadOnlyDictionary<string, string> PartFiles => this.partFiles;

    /// <summary>
    /// Loads the pictures a slide deck refers to, one after the other, and puts each into a file of its own.
    /// </summary>
    /// <param name="deck">The slide deck.</param>
    /// <param name="source">Where the pictures come from.</param>
    /// <param name="logger">Where to report a file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The pictures; a failure removes the files written so far.</returns>
    public static async Task<StagedPictures> LoadAsync(SlideDeckSpec deck, IPictureSource source, ILogger logger, CancellationToken token)
    {
        var staged = new StagedPictures();
        try
        {
            foreach (var number in deck.Slides.SelectMany(slide => slide.Pictures).Distinct())
            {
                var picture = await source.LoadAsync(number, token);
                if (picture is not { Width: > 0, Height: > 0 } || !SUPPORTED_PICTURE_TYPES.TryGetValue(picture.ContentType, out var fileExtension))
                {
                    staged.skipped.Add(number);
                    continue;
                }

                var file = StagedDocument.Create(fileExtension, logger);
                staged.files.Add(file);
                await File.WriteAllBytesAsync(file.FilePath, picture.Data, token);
                staged.pictures[number] = new StagedPicture(file.FilePath, picture.ContentType, picture.Width, picture.Height, picture.IsIcon);
            }
        }
        catch
        {
            staged.Dispose();
            throw;
        }

        return staged;
    }

    /// <summary>
    /// Finds a loaded picture.
    /// </summary>
    /// <param name="number">The 1-based number the model used for the picture.</param>
    /// <param name="picture">The picture; null when it was skipped or the deck does not refer to it.</param>
    /// <returns>Whether the picture was loaded.</returns>
    public bool TryGet(int number, [NotNullWhen(true)] out StagedPicture? picture) => this.pictures.TryGetValue(number, out picture);

    /// <summary>
    /// Places a picture into an image part, which stays empty: the picture comes from its file when the skeleton writes
    /// the presentation, see PackageSkeleton.TryWriteDocument.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="imagePart">The new image part of the slide which shows it.</param>
    public void Place(StagedPicture picture, ImagePart imagePart) => this.partFiles[PackageSkeleton.EntryNameOf(imagePart.Uri)] = picture.FilePath;

    /// <summary>
    /// Removes the files of the pictures.
    /// </summary>
    public void Dispose()
    {
        foreach (var file in this.files)
            file.Dispose();
    }
}