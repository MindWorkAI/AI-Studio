using AIStudio.Dialogs;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// What the user can do with a file, a folder, a web page, or a mail which a place in the app names:
/// copy its path, find it in the file manager, open it, at a page where there is one.
/// </summary>
/// <remarks>
/// Every place which names a file or a folder offers the same buttons the same way, which is why
/// they live here. Each place decides which of them it shows, e.g., a title copies and finds, while
/// the bar above a text opens. A place does not say whether it names a file or a folder, since some
/// do not know: this component finds out. A folder is shown in the file manager, never opened.<br/><br/>
///
/// A file or a folder which is no longer at its place gets a warning instead of the button which
/// would only fail. As long as the folder it was in is there, the file manager shows that one: what
/// was renamed or moved is often close by. Copying its path stays, since it tells where it was.<br/><br/>
///
/// What lies at a path is asked once per path, since a list of sources renders anew with every
/// streamed chunk, and on a thread of its own: on an unreachable network share, the answer takes
/// until the timeout of the share, and a table may ask for a hundred files at once. On the threads
/// of the pool, they would hold up the whole app meanwhile.<br/><br/>
///
/// A web page is copied and opened in the browser. A mail is shown in AI Studio, as long as its
/// mailbox is there. Its address is not copied, since nothing else understands it. Anything else,
/// such as a relative path, gets no buttons at all.<br/><br/>
///
/// Every place which opens a file names it the same way, see GetOpenTooltip, and so does every place
/// which shows a mail, see ShowMailTooltip, also where a title opens it instead of a button.
/// </remarks>
public partial class FileActions : MSGComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileActions).Namespace, nameof(FileActions));

    private new static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FileActions).Namespace, nameof(FileActions));

    /// <summary>
    /// The path of the file or the folder, or the address of the web page or the mail.
    /// </summary>
    [Parameter]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// The page to open a file at, or null to open it at its beginning.
    /// </summary>
    [Parameter]
    public int? PageNumber { get; set; }

    [Parameter]
    public bool ShowCopy { get; set; } = true;

    [Parameter]
    public bool ShowFileManager { get; set; } = true;

    [Parameter]
    public bool ShowOpen { get; set; } = true;

    /// <summary>
    /// Whether a file or a folder which is no longer at its place gets a warning. False where the
    /// caller says so itself, or where another place on the screen warns already.
    /// </summary>
    [Parameter]
    public bool WarnIfMissing { get; set; } = true;

    [Parameter]
    public Placement TooltipPlacement { get; set; } = Placement.Top;

    /// <summary>
    /// Tells the caller whether a file is at its place, once that is known, e.g., so that a title
    /// which opens it stops being a link. A folder counts as no file, since no title opens one.
    /// </summary>
    [Parameter]
    public EventCallback<bool> OnExistenceChecked { get; set; }

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private RuntimeInfoResponse RuntimeInfo { get; init; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    private FileActionsKind kind;

    /// <summary>
    /// The mail which the path names, or the default when it names none.
    /// </summary>
    private SourceMailLocation mail;

    /// <summary>
    /// The path which was looked up last, so that a render with the same path does not ask again.
    /// </summary>
    private string? checkedPath;

    /// <summary>
    /// What lies at the path. Until the answer arrives, the buttons of a file show: most paths name one, and most files are there.
    /// </summary>
    private PathTarget target;

    private bool IsMissing => this.target is PathTarget.MISSING_IN_FOLDER or PathTarget.MISSING;

    private bool OffersFileManager => this.ShowFileManager && this.target is not PathTarget.MISSING;

    private bool OffersOpening => this.ShowOpen && this.target is PathTarget.UNKNOWN or PathTarget.FILE;

    private string FileManagerTooltip => this.target switch
    {
        PathTarget.FOLDER => TA("Show this folder in the file manager of your system"),
        PathTarget.MISSING_IN_FOLDER => TA("Show the parent folder in the file manager of your system"),
        _ => TA("Show this file in the file manager of your system"),
    };

    /// <summary>
    /// Whether a page can reach the program which opens a file, see RuntimeInfoResponseExtensions.
    /// </summary>
    private bool CanOpenAtPage => this.RuntimeInfo.CanOpenDocumentsAtPage;

    /// <summary>
    /// The tooltip of opening a file, at its page where there is one.
    /// </summary>
    /// <remarks>
    /// Inside a Flatpak, no page reaches the program, so the tooltip promises none and says why. Elsewhere,
    /// whether the page arrives depends on the program, and the user hears afterwards when it did not, see
    /// SourceDocumentLocationExtensions.GetPageNotice.
    /// </remarks>
    /// <param name="pageNumber">The page the file opens at, or null when it opens at its beginning.</param>
    /// <param name="canOpenAtPage">Whether a page can reach the program at all; false inside a Flatpak.</param>
    /// <returns>The tooltip.</returns>
    internal static string GetOpenTooltip(int? pageNumber, bool canOpenAtPage) => pageNumber switch
    {
        { } page when canOpenAtPage => string.Format(TB("Open the file at page {0}"), page),
        { } page => string.Format(TB("Open the file. As a Flatpak, AI Studio cannot open it at page {0}, where the passage is."), page),
        _ => TA("Open the file in the program your system uses for it"),
    };

    /// <summary>
    /// The tooltip of showing a mail.
    /// </summary>
    internal static string ShowMailTooltip => TB("Show this mail");

    #region Overrides of ComponentBase

    protected override async Task OnParametersSetAsync()
    {
        this.kind = DetermineKind(this.Path);
        this.mail = SourceExtensions.TryReadMailSourceUrl(this.Path, out var mailLocation) ? mailLocation : default;
        if (this.kind is FileActionsKind.PATH && !string.Equals(this.checkedPath, this.Path, StringComparison.Ordinal))
        {
            var path = this.Path;
            this.checkedPath = path;
            this.target = PathTarget.UNKNOWN;

            var foundTarget = await Task.Factory.StartNew(() => PathTools.FindTarget(path), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            // Another path took over meanwhile, which asks for itself:
            if (!string.Equals(this.checkedPath, path, StringComparison.Ordinal))
                return;

            this.target = foundTarget;
            await this.OnExistenceChecked.InvokeAsync(foundTarget is PathTarget.FILE);
        }

        await base.OnParametersSetAsync();
    }

    #endregion

    /// <summary>
    /// Tells a web page and a mail from a path on this computer by its text.
    /// </summary>
    /// <remarks>
    /// Only an absolute path counts: a relative one would name another file depending on where it is
    /// opened from.
    /// </remarks>
    internal static FileActionsKind DetermineKind(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return FileActionsKind.NONE;

        if (Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            return FileActionsKind.WEB_PAGE;

        if (SourceExtensions.TryReadMailSourceUrl(path, out _))
            return FileActionsKind.MAIL;

        return System.IO.Path.IsPathRooted(path) && (uri is null || uri.IsFile)
            ? FileActionsKind.PATH
            : FileActionsKind.NONE;
    }

    private async Task CopyPath() => await this.RustService.CopyText2Clipboard(this.Path);

    private async Task ShowInFileManager() => await this.RustService.ShowInFileManagerAsync(this.Path);

    private async Task Open() => await new SourceDocumentLocation(this.Path, this.PageNumber).OpenAsync(this.RustService);

    private async Task ShowMail() => await MailViewerDialog.OpenDialogAsync(this.DialogService, this.mail.MailboxId, this.mail.MailId);
}