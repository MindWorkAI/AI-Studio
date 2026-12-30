using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using MimeKit;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the images which came with a mail are fetched from its server, and nothing else is.
/// </summary>
[TestFixture]
public sealed class MailEmbeddedImagesTests
{
    private static readonly HashSet<MailImageKind> EMBEDDED = [MailImageKind.EMBEDDED];

    [Test]
    public async Task OnlyTheImagesAreFetchedAndTheMailStaysUnread()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("images-and-attachments.eml"));
        var (loader, images) = await OpenAsync(sync, "Ja\u0308hrlicher Bericht – grüße 한");
        sync.Server.ForgetCommands();

        var result = await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        var fetches = sync.Server.Commands.Where(command => command.StartsWith("UID FETCH", StringComparison.Ordinal) && command.Contains("BODY", StringComparison.Ordinal) && !command.Contains("BODYSTRUCTURE", StringComparison.Ordinal)).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.FOUND));
            Assert.That(images.GetLoaded(EMBEDDED).Keys, Is.EquivalentTo(new[] { "cid:logo%40example.net", "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7" }));
            Assert.That(images.CountIssues(EMBEDDED, MailImageIssue.NOT_SUPPORTED), Is.EqualTo(2), "The drawing is an SVG, and the forged image is a web page.");
            Assert.That(images.GetMissing(MailImageKind.EMBEDDED), Is.Empty);
            Assert.That(fetches, Has.Count.EqualTo(3), "The logo, the drawing, and the forged image.");
            Assert.That(fetches, Has.All.Contains("BODY.PEEK[1.2."));
            Assert.That(sync.Server.Commands, Has.None.StartsWith("SELECT").And.None.Contains("UID STORE"));
            Assert.That(sync.SignIns, Is.EqualTo(1));
        }
    }

    [TestCase("cid:übersicht-日本@example.net", "übersicht-日本@example.net")]
    [TestCase("cid:%C3%BCbersicht-%E6%97%A5%E6%9C%AC@example.net", "übersicht-日本@example.net")]
    [TestCase("cid:Ma%CC%88rz@example.net", "Ma\u0308rz@example.net")]
    [TestCase("CID:image001.png@01DC7A3F.5B2E8D10", "image001.png@01DC7A3F.5B2E8D10")]
    [TestCase("cid:100%25@example.net", "100%25@example.net")]
    public async Task AnImageIsFoundByItsId(string source, string contentId)
    {
        await using var sync = await CreateSyncedAsync(CreateMessage([source], CreateImage(contentId)));
        var (loader, images) = await OpenAsync(sync);
        await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        Assert.That(images.GetLoaded(EMBEDDED).Keys, Is.EqualTo(new[] { source }));
    }

    [Test]
    public async Task AnImageTheMailOnlyNamesIsNotThere()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage(["cid:logo@example.net"], CreateImage("another@example.net")));
        var (loader, images) = await OpenAsync(sync);
        await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        Assert.That(images.CountIssues(EMBEDDED, MailImageIssue.NOT_IN_MAIL), Is.EqualTo(1));
    }

    [Test]
    public async Task ATooLargeImageIsNotFetched()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage(["cid:large", "cid:small"], CreateImage("large", MailImages.MAX_IMAGE_BYTES + 100_000), CreateImage("small")));
        var (loader, images) = await OpenAsync(sync);
        sync.Server.ForgetCommands();
        await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(EMBEDDED).Keys, Is.EqualTo(new[] { "cid:small" }));
            Assert.That(images.CountIssues(EMBEDDED, MailImageIssue.TOO_LARGE), Is.EqualTo(1));
            Assert.That(sync.Server.Commands, Has.None.Contains("BODY.PEEK[2]"));
        }
    }

    [Test]
    public async Task WhatTheTimeWasTooShortForCanBeAskedForAgain()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage(["cid:logo", "cid:missing"], CreateImage("logo")));
        var (loader, images) = await OpenAsync(sync, timeLimit: TimeSpan.Zero);
        var result = await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.FOUND));
            Assert.That(images.GetMissing(MailImageKind.EMBEDDED).Select(image => image.Source), Is.EqualTo(new[] { "cid:logo" }));
        }

        var (unhurriedLoader, _) = await OpenAsync(sync);
        await unhurriedLoader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        Assert.That(images.GetLoaded(EMBEDDED).Keys, Is.EqualTo(new[] { "cid:logo" }));
    }

    [Test]
    public async Task ImagesWithinTheHtmlNeedNoConnection()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage(["data:image/gif;base64,R0lGODlhAQABAA"]));
        var (_, images) = await OpenAsync(sync);
        var access = new SyncedMailboxAccess(sync) { Refusal = MailboxLeaseStatus.SIGN_IN_REFUSED };
        var loader = await CreateLoaderAsync(sync, access, "Bilder", null);
        var result = await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Outcome, Is.EqualTo(MailSearchOutcome.FOUND));
            Assert.That(images.GetLoaded(EMBEDDED), Has.Count.EqualTo(1));
            Assert.That(access.Leases, Is.Zero);
        }
    }

    [Test]
    public async Task AnImageOnAnUnreachableServerStaysMissing()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage(["cid:logo"], CreateImage("logo")));
        var (_, images) = await OpenAsync(sync);
        var loader = await CreateLoaderAsync(sync, new SyncedMailboxAccess(sync) { Refusal = MailboxLeaseStatus.TIMED_OUT }, "Bilder", null);
        var result = await loader.LoadEmbeddedImagesAsync(images, NothingToReport, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.LeaseStatus, Is.EqualTo(MailboxLeaseStatus.TIMED_OUT));
            Assert.That(result.MayWorkLater, Is.True);
            Assert.That(images.GetMissing(MailImageKind.EMBEDDED), Has.Count.EqualTo(1));
        }
    }

    private static Task NothingToReport() => Task.CompletedTask;

    private static MimeMessage CreateMessage(IEnumerable<string> sources, params MimeEntity[] images)
    {
        var related = new MultipartRelated { new TextPart("html") { Text = $"<p>Text</p>{string.Concat(sources.Select(source => $"""<img src="{source}">"""))}" } };
        foreach (var image in images)
            related.Add(image);

        return new([new MailboxAddress("Erika Musterfrau", "erika.musterfrau@example.org")], [new MailboxAddress("Max Mustermann", "max.mustermann@example.org")], "Bilder", related);
    }

    private static MimePart CreateImage(string contentId, int length = 100)
    {
        var content = new byte[length];
        "GIF89a"u8.CopyTo(content);
        return new("image", "png")
        {
            ContentId = contentId,
            Content = new MimeContent(new MemoryStream(content)),
            ContentTransferEncoding = ContentEncoding.Base64,
            ContentDisposition = new(ContentDisposition.Inline),
        };
    }

    private static async Task<MailboxSync> CreateSyncedAsync(MimeMessage message)
    {
        var sync = await MailboxSync.CreateAsync();
        sync.Inbox.Add("message", message);
        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        await sync.WaitForIdleAsync();
        return sync;
    }

    /// <summary>
    /// Reads a mail as the viewer does, which finds out about its images.
    /// </summary>
    private static async Task<OpenedMail> OpenAsync(MailboxSync sync, string subject = "Bilder", TimeSpan? timeLimit = null)
    {
        var loader = await CreateLoaderAsync(sync, new SyncedMailboxAccess(sync), subject, timeLimit);
        var result = await loader.LoadFromServerAsync(NothingToReport, CancellationToken.None);
        return new(loader, new MailImages(result.Value!.Images));
    }

    private static async Task<MailViewLoader> CreateLoaderAsync(MailboxSync sync, IMailboxAccess access, string subject, TimeSpan? timeLimit) =>
        new(access, sync.Store.Client, MailboxSync.MAILBOX_ID, (await sync.GetStoredMailAsync(subject)).MailId) { ImageTimeLimit = timeLimit ?? TimeSpan.FromMinutes(1) };

    /// <summary>
    /// A mail the user has open.
    /// </summary>
    private sealed record OpenedMail(MailViewLoader Loader, MailImages Images);
}