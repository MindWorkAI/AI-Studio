using AIStudio.Tools.Mail;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lets the user decide which images of a mail are shown, and loads them.
/// </summary>
/// <remarks>
/// No image is shown before the user asks for it. The decision holds for this one mail, as long as
/// it is open, and is stored nowhere.
/// </remarks>
public partial class MailImageSwitches : MSGComponentBase
{
    /// <summary>
    /// Loads the images.
    /// </summary>
    [Parameter]
    public MailViewLoader Loader { get; set; } = null!;

    /// <summary>
    /// The images a reader of the mail would see. They must not change while this component is there.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MailImageReference> References { get; set; } = [];

    /// <summary>
    /// Tells which images to show now, each as a data: URL by MailImageReference.Source.
    /// </summary>
    [Parameter]
    public EventCallback<IReadOnlyDictionary<string, string>> OnImagesChosen { get; set; }

    [Inject]
    private MailWebImages WebImages { get; init; } = null!;

    [Inject]
    private ILogger<MailImageSwitches> Logger { get; init; } = null!;

    /// <summary>
    /// Stops loading once the user closes the viewer.
    /// </summary>
    private readonly CancellationTokenSource closing = new();

    private CancellationToken closingToken;

    private readonly HashSet<MailImageKind> shownKinds = [];

    private readonly List<string> notices = [];

    private MailImages images = new([]);

    private bool isLoading;

    /// <summary>
    /// What AI Studio does while it loads images.
    /// </summary>
    private string progress = string.Empty;

    /// <summary>
    /// Why the last attempt could not load the images from a place, empty when nothing went wrong.
    /// </summary>
    private readonly Dictionary<MailImageKind, string> failures = [];

    private bool canTryAgain;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.closingToken = this.closing.Token;
        this.images = new MailImages(this.References);
        await base.OnInitializedAsync();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.closing.Cancel();
        this.closing.Dispose();
        base.DisposeResources();
    }

    #endregion

    private async Task SwitchAsync(MailImageKind kind, bool isOn)
    {
        if (!isOn)
        {
            this.shownKinds.Remove(kind);
            await this.ShowAsync();
            return;
        }

        this.shownKinds.Add(kind);
        await this.LoadMissingAsync([kind]);
    }

    private Task TryAgainAsync() => this.LoadMissingAsync([..this.shownKinds.Order()]);

    private async Task LoadMissingAsync(IReadOnlyList<MailImageKind> kinds)
    {
        this.isLoading = true;
        foreach (var kind in kinds.Where(kind => this.images.GetMissing(kind).Count > 0))
        {
            try
            {
                this.failures[kind] = await (kind is MailImageKind.EMBEDDED ? this.LoadEmbeddedAsync() : this.LoadFromWebAsync());
            }
            catch (Exception) when (this.closingToken.IsCancellationRequested)
            {
                // The user closed the viewer.
                return;
            }
            catch (Exception exception)
            {
                this.Logger.LogError(exception, "Failed to load the images of a mail for the viewer.");
                this.failures[kind] = T("AI Studio could not load the images because of an unexpected error. The log file has the details.");
            }
        }

        await this.ShowAsync();
        this.isLoading = false;
    }

    /// <summary>
    /// Loads the missing images which came with the mail.
    /// </summary>
    /// <returns>Why this failed, empty when it did not.</returns>
    private async Task<string> LoadEmbeddedAsync()
    {
        this.ShowProgress(T("AI Studio is getting the images from the mail server."));
        return (await Task.Run(() => this.Loader.LoadEmbeddedImagesAsync(this.images, this.ReportSearchAsync, this.closingToken), this.closingToken)).Explanation;
    }

    /// <summary>
    /// Loads the missing images from the web.
    /// </summary>
    /// <returns>Always empty: what keeps one image away says nothing about the others.</returns>
    private async Task<string> LoadFromWebAsync()
    {
        this.ShowProgress(T("AI Studio is getting the images from the web."));
        await Task.Run(() => this.WebImages.LoadAsync(this.images, this.closingToken), this.closingToken);
        return string.Empty;
    }

    private void ShowProgress(string text)
    {
        this.progress = text;
        this.StateHasChanged();
    }

    private Task ReportSearchAsync() => this.InvokeAsync(() => this.ShowProgress(TA("The mail is no longer where AI Studio found it before. AI Studio is syncing the mailbox to look for it, which may take a few minutes. You can close this dialog at any time.")));

    /// <summary>
    /// Hands over the images to show, and says what keeps the others away.
    /// </summary>
    private async Task ShowAsync()
    {
        this.notices.Clear();
        foreach (var issue in Enum.GetValues<MailImageIssue>())
        {
            if (this.images.CountIssues(this.shownKinds, issue) is > 0 and var count)
                this.notices.Add(issue.Describe(count));
        }

        this.canTryAgain = false;
        foreach (var kind in this.shownKinds.Order())
        {
            if (this.images.GetMissing(kind).Count is not (> 0 and var missingCount))
                continue;

            this.canTryAgain = true;
            this.notices.Add(string.Format(kind is MailImageKind.EMBEDDED ? T("Not loaded from the mail server: {0}") : T("Not loaded from the web, e.g., since a server did not answer or no longer has the image: {0}"), missingCount.CompactCount()));
            if (this.failures.GetValueOrDefault(kind) is { Length: > 0 } failure)
                this.notices.Add(failure);
        }

        await this.OnImagesChosen.InvokeAsync(this.images.GetLoaded(this.shownKinds));
    }
}