using AIStudio.Dialogs;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows the sources an answer rests on, grouped and numbered the way the export is.
/// </summary>
/// <remarks>
/// This list used to be Markdown, which read correctly but could not be clicked where it mattered:
/// a Markdown renderer hands every link to the browser, and the browser refuses a file address on a
/// page it loaded over http. A source of the user's own documents therefore did nothing at all.
/// Written out as components, an entry can hand its document to the runtime instead, together with
/// the page the passage was found on.
/// </remarks>
public partial class SourcesList : MSGComponentBase
{
    //
    // The name is about the alignment the function uses, not about the page: it brings the element
    // into view with its end at the bottom, which for a list at the end of an answer shows all of it.
    //
    private const string SCROLL_INTO_VIEW_FUNCTION = "scrollToBottom";

    /// <summary>
    /// The sources to show.
    /// </summary>
    [Parameter]
    public IList<Source> Sources { get; set; } = [];

    /// <summary>
    /// The passages the AI received from the sources, which the user can read below each of them.
    /// </summary>
    [Parameter]
    public IReadOnlyList<SourcePassage> Passages { get; set; } = [];

    /// <summary>
    /// Gives the ID of the provider of the chat, which checks a mail for warning signs unless the user picked another one for that. Null where there is no chat.
    /// </summary>
    [Parameter]
    public Func<string?>? ChatProviderIdFunc { get; set; }

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private RuntimeInfoResponse RuntimeInfo { get; init; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private IJSRuntime JsRuntime { get; init; } = null!;

    [Inject]
    private MailMarkingReader MailMarkingReader { get; init; } = null!;

    [Inject]
    private MailTrustService MailTrustService { get; init; } = null!;

    [Inject]
    private ILogger<SourcesList> Logger { get; init; } = null!;

    private readonly CancellationTokenSource disposal = new();

    private CancellationToken disposalToken;

    private readonly List<SourceEntryGroup> groups = [];

    /// <summary>
    /// The mails whose markings and ratings were asked for, whatever the answer was.
    /// </summary>
    private readonly HashSet<SourceMailLocation> askedMails = [];

    /// <summary>
    /// How the sender marked the mails, and whether they are encrypted. A mail without any marking is missing.
    /// </summary>
    private readonly Dictionary<SourceMailLocation, MailMarking> mailMarkings = [];

    /// <summary>
    /// What is known about the warning signs of the mails. A mail which nobody checked is missing.
    /// </summary>
    private readonly Dictionary<SourceMailLocation, MailTrustAssessment> mailAssessments = [];

    private ElementReference listElement;

    /// <summary>
    /// Brings this list into view.
    /// </summary>
    /// <remarks>
    /// The counter above an answer says how many sources it rests on; this is how it takes the
    /// reader to them. The element stays here, where it is rendered, rather than being handed to
    /// whoever wants to scroll to it.
    /// </remarks>
    public async Task ScrollIntoViewAsync() => await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, SCROLL_INTO_VIEW_FUNCTION, this.listElement);

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.disposalToken = this.disposal.Token;
        await base.OnInitializedAsync();
        this.ApplyFilters([], [ Event.MAIL_TRUST_RATED ]);
    }

    protected override async Task OnParametersSetAsync()
    {
        this.RebuildGroups();
        await base.OnParametersSetAsync();
        await this.ReadAboutNewMailsAsync();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        if (triggeredEvent is not Event.MAIL_TRUST_RATED || data is not SourceMailLocation ratedMail || !this.askedMails.Contains(ratedMail))
            return;

        await this.ReadMailAssessmentsAsync([ratedMail]);
        this.StateHasChanged();
    }

    protected override void DisposeResources()
    {
        this.disposal.Cancel();
        this.disposal.Dispose();
        base.DisposeResources();
    }

    #endregion

    /// <summary>
    /// Reads the sources once per render instead of once per entry and render.
    /// </summary>
    /// <remarks>
    /// Where a source points is answered by looking at its link, and while an answer streams, this
    /// runs again for every chunk. The previous Markdown list was rebuilt and parsed just as often,
    /// so this is the cheaper of the two, but it is still worth doing once for the whole list.
    /// </remarks>
    private void RebuildGroups()
    {
        this.groups.Clear();
        var passagesBySource = this.Passages.SortBySource();
        foreach (var group in this.Sources.GroupSources())
        {
            var entries = new List<SourceEntry>(group.Sources.Count);
            foreach (var numberedSource in group.Sources)
            {
                var document = numberedSource.Source.TryGetDocumentLocation(out var location) ? location : (SourceDocumentLocation?)null;
                var mail = numberedSource.Source.TryGetMailLocation(out var mailLocation) && this.SettingsManager.HasMailbox(mailLocation.MailboxId) ? mailLocation : (SourceMailLocation?)null;
                var passages = passagesBySource.GetPassagesOf(numberedSource.Source);

                //
                // Pages are links only into a document, and only under the name the title of the
                // source was made with, see SourcePassageExtensions.NamePassagesInTitles. Parts of a
                // document without pages are nothing a program can open, so their title stays as it is:
                //
                var name = passages.Count > 0 ? passages[0].DataSourceName : string.Empty;
                var pages = document is not null && !string.IsNullOrWhiteSpace(name) && passages.GetLocation() is { ArePages: true } pageLocation ? pageLocation : null;

                entries.Add(new(numberedSource.Number, numberedSource.Source.Title, numberedSource.Source.URL, document, mail, numberedSource.Source.HasNoLink(), passages, name, pages, numberedSource.Source.Reference, numberedSource.Source.Reference?.ToCitationWithLicense() ?? []));
            }

            this.groups.Add(new(group.Heading, entries));
        }
    }

    /// <summary>
    /// Reads how the mails which are new in the list are marked and rated.
    /// </summary>
    /// <remarks>
    /// Once for each mail, whatever the answer is: while an answer streams, this runs for every chunk, and a list without
    /// new mails asks nothing. The list shows without both until they are there. The markings come first, since they are read faster.
    /// </remarks>
    private async Task ReadAboutNewMailsAsync()
    {
        var newMails = this.groups.SelectMany(group => group.Entries).Select(entry => entry.Mail).OfType<SourceMailLocation>().Where(this.askedMails.Add).ToList();
        if (newMails.Count is 0)
            return;

        await this.ReadMailMarkingsAsync(newMails);
        this.StateHasChanged();
        await this.ReadMailAssessmentsAsync(newMails);
    }

    private async Task ReadMailMarkingsAsync(IReadOnlyList<SourceMailLocation> newMails)
    {
        try
        {
            foreach (var (mail, marking) in await this.MailMarkingReader.ReadAsync(newMails, this.disposalToken))
                this.mailMarkings[mail] = marking;
        }
        catch (Exception) when (this.disposalToken.IsCancellationRequested)
        {
            // Nobody sees the list anymore.
        }
        catch (Exception exception)
        {
            this.Logger.LogWarning(exception, "Could not read the markings of {MailCount} mails among the sources of an answer.", newMails.Count);
        }
    }

    private async Task ReadMailAssessmentsAsync(IReadOnlyList<SourceMailLocation> mails)
    {
        try
        {
            foreach (var (mail, assessment) in await this.MailTrustService.ReadKnownAsync(mails, this.disposalToken))
                this.mailAssessments[mail] = assessment;
        }
        catch (Exception) when (this.disposalToken.IsCancellationRequested)
        {
            // Nobody sees the list anymore.
        }
        catch (Exception exception)
        {
            this.Logger.LogWarning(exception, "Could not read the ratings of {MailCount} mails among the sources of an answer.", mails.Count);
        }
    }

    private string PassagesTooltip(SourceEntry entry) => entry.Passages.Count is 1
        ? T("Show the passage the AI received from this source")
        : string.Format(T("Show the {0} passages the AI received from this source"), entry.Passages.Count.CompactCount());

    private async Task ShowPassages(SourceEntry entry) => await SourcePassagesDialog.OpenDialogAsync(this.DialogService, entry.Passages, entry.Document);

    private async Task CopyCitation(BibliographicReference reference) => await this.RustService.CopyText2Clipboard(reference.ToCitationText());

    private async Task OpenDocument(SourceDocumentLocation document) => await document.OpenAsync(this.RustService);

    private async Task ShowMail(SourceMailLocation mail) => await MailViewerDialog.OpenDialogAsync(this.DialogService, mail, this.ChatProviderIdFunc);

    /// <summary>
    /// Whether a page can reach the program which opens a document, see RuntimeInfoResponseExtensions.
    /// </summary>
    private bool CanOpenAtPage => this.RuntimeInfo.CanOpenDocumentsAtPage;

    /// <summary>
    /// The files of sources which are no longer at their place, by their paths, as FileActions found out.
    /// </summary>
    private readonly HashSet<string> missingFiles = new(PathTools.COMPARER);

    private bool IsMissing(SourceEntry entry) => entry.Document is { } document && this.missingFiles.Contains(document.Path);

    /// <summary>
    /// Keeps whether the file of a source is at its place, so that its title stops being a link when it is not.
    /// </summary>
    private void NoteExistence(SourceEntry entry, bool exists)
    {
        if (entry.Document is not { } document)
            return;

        if (exists)
            this.missingFiles.Remove(document.Path);
        else
            this.missingFiles.Add(document.Path);
    }

    /// <summary>
    /// One group of the list, prepared so that the markup only has to show it.
    /// </summary>
    /// <param name="Heading">The heading above the group.</param>
    /// <param name="Entries">The entries of the group, in the order they are shown.</param>
    private readonly record struct SourceEntryGroup(string Heading, IReadOnlyList<SourceEntry> Entries);

    /// <summary>
    /// One entry of the list, prepared so that the markup only has to show it.
    /// </summary>
    /// <param name="Number">The number the source is listed under.</param>
    /// <param name="Title">The title of the source.</param>
    /// <param name="Link">The address of the source, which a web source is opened by.</param>
    /// <param name="Document">The document the source names, or null when it names none.</param>
    /// <param name="Mail">The mail the source names, or null when it names none, or its mailbox is no longer there.</param>
    /// <param name="HasNoLink">Whether no browser can open the source by its address, so that it is shown as text unless AI Studio opens it itself.</param>
    /// <param name="Passages">The passages the AI received from the source; empty when it received none, or the chat is older than these.</param>
    /// <param name="Name">The name of the source without its location, or empty when it has no passages.</param>
    /// <param name="Location">The pages of the passages in the document, each to be opened on its own, or null when there are none.</param>
    /// <param name="Reference">What somebody needs to cite the source, or null when nobody knows it, as for a web page.</param>
    /// <param name="Citation">The citation with the license, as shown below the title; empty when there is none.</param>
    private readonly record struct SourceEntry(int Number, string Title, string Link, SourceDocumentLocation? Document, SourceMailLocation? Mail, bool HasNoLink, IReadOnlyList<SourcePassage> Passages, string Name, PassageLocation? Location, BibliographicReference? Reference, IReadOnlyList<BibliographicReferencePart> Citation);
}