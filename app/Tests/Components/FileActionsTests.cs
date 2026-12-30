using AIStudio.Components;
using AIStudio.Tools;

using Microsoft.AspNetCore.Components;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks which actions a path gets: those of a file, those of a folder, those of a web page, those of a mail, or none.
/// </summary>
/// <remarks>
/// A button which cannot work must not show: a relative path would open another file depending on
/// where it is opened from, and nobody finds a mail whose mailbox is gone. Nothing asserts on the
/// tooltips, which reach the page only once the mouse is over a button.
/// </remarks>
[TestFixture]
public sealed class FileActionsTests
{
    private const string MAILBOX_ID = "6a1f2b3c-4d5e-4f60-8a7b-9c0d1e2f3a4b";

    private static readonly string MAIL_ADDRESS = SourceExtensions.CreateMailSourceUrl(MAILBOX_ID, "mail-1");

    private string folder = string.Empty;
    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer()
    {
        this.renderer = new();
        this.folder = Directory.CreateTempSubdirectory("ai-studio-file-actions-").FullName;
    }

    [OneTimeTearDown]
    public async Task DisposeRendererAsync()
    {
        await this.renderer.DisposeAsync();
        Directory.Delete(this.folder, true);
    }

    [Test]
    public void AnAbsolutePathIsAPath() => Assert.That(FileActions.DetermineKind(Path.Combine(Path.GetTempPath(), "minutes.pdf")), Is.EqualTo(FileActionsKind.PATH));

    [TestCase("https://example.org/budget-2026")]
    [TestCase("http://intranet.example.org/wiki/page")]
    public void AWebAddressIsAWebPage(string address) => Assert.That(FileActions.DetermineKind(address), Is.EqualTo(FileActionsKind.WEB_PAGE));

    [TestCase("")]
    [TestCase("notes/minutes.txt")]
    public void ARelativePathOrNothingGetsNoActions(string path) => Assert.That(FileActions.DetermineKind(path), Is.EqualTo(FileActionsKind.NONE));

    [Test]
    public void TheAddressOfAMailIsAMail() => Assert.That(FileActions.DetermineKind(MAIL_ADDRESS), Is.EqualTo(FileActionsKind.MAIL));

    [Test]
    public void WhatOnlyADataSourceKnowsGetsNoActions() => Assert.That(FileActions.DetermineKind(SourceExtensions.CreateRetrievalSourceUrl("handbook.pdf", "docs/handbook.pdf")), Is.EqualTo(FileActionsKind.NONE));

    /// <summary>
    /// The list of files which AI Studio could not embed names more than files: a mail by its key, and a failure about a whole
    /// data source by the name the user gave it. The embedding page hands all of them over as they are.
    /// </summary>
    [TestCase("9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
    [TestCase("Projektakten 2026")]
    [TestCase("Übersicht: Verträge / 日本")]
    public void WhatTheEmbeddingPageNamesBesidesFilesGetsNoActions(string documentKey) => Assert.That(FileActions.DetermineKind(documentKey), Is.EqualTo(FileActionsKind.NONE));

    /// <summary>
    /// Inside a Flatpak, no page reaches the program, so the tooltip must not promise one. It still names
    /// the page, since that is where the passage is. Nothing asserts on the wording, which I18N decides.
    /// </summary>
    [Test]
    public void WhereNoPageCanArriveTheTooltipPromisesNone()
    {
        var promise = FileActions.GetOpenTooltip(33, canOpenAtPage: true);
        var withoutPromise = FileActions.GetOpenTooltip(33, canOpenAtPage: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutPromise, Is.Not.EqualTo(promise));
            Assert.That(withoutPromise, Does.Contain("33"));
        }
    }

    [Test]
    public async Task AFileIsShownAndOpened()
    {
        var path = Path.Combine(this.folder, "Übersicht 日本.md");
        await File.WriteAllTextAsync(path, "-");

        await this.AssertActionsAsync(path, warns: false, offersFileManager: true, offersOpening: true, isFile: true);
    }

    /// <summary>
    /// The list of files which AI Studio could not embed names folders as well, e.g., one it may not read.
    /// </summary>
    [Test]
    public async Task AFolderIsShownButNeverOpened()
    {
        var path = Directory.CreateDirectory(Path.Combine(this.folder, "Ma\u0308rz")).FullName;

        await this.AssertActionsAsync(path, warns: false, offersFileManager: true, offersOpening: false, isFile: false);
    }

    [Test]
    public async Task AMissingFileOffersTheFolderItWasIn()
    {
        var path = Path.Combine(this.folder, "Verschoben.md");

        await this.AssertActionsAsync(path, warns: true, offersFileManager: true, offersOpening: false, isFile: false);
    }

    [Test]
    public async Task AMissingFileWhoseFolderIsGoneAsWellOnlyWarns()
    {
        var path = Path.Combine(this.folder, "Gelöscht", "Bericht.md");

        await this.AssertActionsAsync(path, warns: true, offersFileManager: false, offersOpening: false, isFile: false);
    }

    /// <summary>
    /// Where the caller warns itself, the folder is still offered.
    /// </summary>
    [Test]
    public async Task WithoutTheWarningTheFolderIsStillOffered()
    {
        var html = await this.RenderAsync(Path.Combine(this.folder, "Verschoben.md"), new() { [nameof(FileActions.WarnIfMissing)] = false });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.WARNING), Is.False);
            Assert.That(ShowsIcon(html, AppIcons.FOLDER_OPEN), Is.True);
        }
    }

    /// <summary>
    /// A place which only opens files, such as the bar above a text, gets no button to the file manager, whatever lies at the path.
    /// </summary>
    [Test]
    public async Task WhereTheFileManagerIsNotOfferedAMissingFileOffersNoFolder()
    {
        var html = await this.RenderAsync(Path.Combine(this.folder, "Verschoben.md"), new() { [nameof(FileActions.ShowFileManager)] = false });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.WARNING), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.FOLDER_OPEN), Is.False);
        }
    }

    [Test]
    public async Task AMailIsShownButItsAddressIsNotCopied()
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        var html = await this.RenderAsync(MAIL_ADDRESS, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.MAIL_SHOW), Is.True);
            Assert.That(ShowsIcon(html, AppIcons.COPY), Is.False, "Nothing but AI Studio understands the address.");
        }
    }

    [Test]
    public async Task WhereATitleShowsTheMailThereIsNoButton()
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        Assert.That((await this.RenderAsync(MAIL_ADDRESS, new() { [nameof(FileActions.ShowOpen)] = false })).Trim(), Is.Empty);
    }

    [Test]
    public async Task AMailWhoseMailboxIsGoneGetsNoActions()
    {
        this.renderer.UseMailboxes("another-mailbox");
        Assert.That((await this.RenderAsync(MAIL_ADDRESS, [])).Trim(), Is.Empty);
    }

    private async Task AssertActionsAsync(string path, bool warns, bool offersFileManager, bool offersOpening, bool isFile)
    {
        bool? toldExistence = null;
        var html = await this.RenderAsync(path, new() { [nameof(FileActions.OnExistenceChecked)] = EventCallback.Factory.Create<bool>(this, exists => toldExistence = exists) });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.COPY), Is.True, "The path can always be copied.");
            Assert.That(ShowsIcon(html, AppIcons.WARNING), Is.EqualTo(warns), "Warning");
            Assert.That(ShowsIcon(html, AppIcons.FOLDER_OPEN), Is.EqualTo(offersFileManager), "Show in the file manager");
            Assert.That(ShowsIcon(html, AppIcons.OPEN_EXTERNAL), Is.EqualTo(offersOpening), "Open");
            Assert.That(toldExistence, Is.EqualTo(isFile), "Only a file may become a link which opens it.");
        }
    }

    private Task<string> RenderAsync(string path, Dictionary<string, object?> parameters) => this.renderer.RenderAsync<FileActions>(new(parameters) { [nameof(FileActions.Path)] = path });
}