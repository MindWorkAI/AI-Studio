namespace AIStudio.Tools.Mail;

/// <summary>
/// The images of a mail the user has open: which ones are loaded, and what keeps the others away.
/// </summary>
/// <remarks>
/// The images stay in memory as long as the mail is open, so all of them together are limited,
/// wherever they come from. Several images may be loaded at the same time.
/// </remarks>
/// <param name="references">The images a reader of the mail would see, each one once.</param>
public sealed class MailImages(IReadOnlyList<MailImageReference> references)
{
    public const int MAX_IMAGE_BYTES = 5 * 1024 * 1024;

    public const int MAX_TOTAL_BYTES = 20 * 1024 * 1024;

    public const int MAX_IMAGES = 50;

    private readonly Lock accessLock = new();

    private readonly Dictionary<MailImageReference, string> loadedImages = [];

    private readonly Dictionary<MailImageReference, MailImageIssue> issues = [];

    private int totalBytes;

    /// <summary>
    /// Counts the images from one place, whether they are loaded or not.
    /// </summary>
    public int Count(MailImageKind kind) => references.Count(image => image.Kind == kind);

    /// <summary>
    /// Finds the images which are neither loaded nor known to stay away.
    /// </summary>
    /// <param name="kind">Where the images come from.</param>
    /// <returns>The images, in the order of the mail.</returns>
    public IReadOnlyList<MailImageReference> GetMissing(MailImageKind kind)
    {
        lock (this.accessLock)
            return references.Where(image => image.Kind == kind && !this.loadedImages.ContainsKey(image) && !this.issues.ContainsKey(image)).ToList();
    }

    /// <summary>
    /// Finds the images to show.
    /// </summary>
    /// <param name="kinds">Where the images may come from.</param>
    /// <returns>Each loaded image as a data: URL, by MailImageReference.Source.</returns>
    public IReadOnlyDictionary<string, string> GetLoaded(IReadOnlySet<MailImageKind> kinds)
    {
        lock (this.accessLock)
            return this.loadedImages.Where(image => kinds.Contains(image.Key.Kind)).ToDictionary(image => image.Key.Source, image => image.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// Counts the images which stay away.
    /// </summary>
    /// <param name="kinds">Where the images come from.</param>
    /// <param name="issue">What keeps them away.</param>
    public int CountIssues(IReadOnlySet<MailImageKind> kinds, MailImageIssue issue)
    {
        lock (this.accessLock)
            return this.issues.Count(image => image.Value == issue && kinds.Contains(image.Key.Kind));
    }

    /// <summary>
    /// Whether an image of this size may still be shown.
    /// </summary>
    public bool HasRoomFor(long imageBytes)
    {
        lock (this.accessLock)
            return this.HasRoomForLocked(imageBytes);
    }

    /// <summary>
    /// Keeps the content of an image, when it is one AI Studio shows.
    /// </summary>
    public void Add(MailImageReference image, ReadOnlySpan<byte> content)
    {
        var mediaType = RasterImageSignature.ReadMediaType(content);
        lock (this.accessLock)
        {
            if (mediaType is null)
                this.issues[image] = MailImageIssue.NOT_SUPPORTED;
            else if (!this.HasRoomForLocked(content.Length))
                this.issues[image] = MailImageIssue.TOO_LARGE;
            else if (this.loadedImages.TryAdd(image, $"data:{mediaType};base64,{Convert.ToBase64String(content)}"))
                this.totalBytes += content.Length;
        }
    }

    /// <summary>
    /// Notes why an image stays away.
    /// </summary>
    public void Reject(MailImageReference image, MailImageIssue issue)
    {
        lock (this.accessLock)
            this.issues[image] = issue;
    }

    private bool HasRoomForLocked(long imageBytes) => imageBytes <= MAX_IMAGE_BYTES && this.totalBytes + imageBytes <= MAX_TOTAL_BYTES && this.loadedImages.Count < MAX_IMAGES;
}