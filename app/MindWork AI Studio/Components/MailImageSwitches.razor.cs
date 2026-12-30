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
    /// Why the last attempt could not load every image, empty when it could.
    /// </summary>
    private string failure = string.Empty;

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
        await this.LoadMissingAsync();
    }

    private async Task LoadMissingAsync()
    {
        this.isLoading = true;
        this.failure = string.Empty;
        this.canTryAgain = false;

        try
        {
            if (this.shownKinds.Contains(MailImageKind.EMBEDDED) && this.images.GetMissing(MailImageKind.EMBEDDED).Count > 0)
                await this.LoadEmbeddedAsync();
        }
        catch (OperationCanceledException) when (this.closingToken.IsCancellationRequested)
        {
            // The user closed the viewer.
            return;
        }
        catch (Exception exception)
        {
            this.Logger.LogError(exception, "Failed to load the images of a mail for the viewer.");
            this.failure = T("AI Studio could not load the images because of an unexpected error. The log file has the details.");
            this.canTryAgain = true;
        }

        await this.ShowAsync();
        this.isLoading = false;
    }

    private async Task LoadEmbeddedAsync()
    {
        this.progress = T("AI Studio is getting the images from the mail server.");
        var result = await Task.Run(() => this.Loader.LoadEmbeddedImagesAsync(this.images, this.ReportSearchAsync, this.closingToken), this.closingToken);
        this.failure = result.Explanation;
        this.canTryAgain = result.Outcome is MailSearchOutcome.FOUND || result.MayWorkLater;
    }

    private Task ReportSearchAsync() => this.InvokeAsync(() =>
    {
        this.progress = TA("The mail is no longer where AI Studio found it before. AI Studio is syncing the mailbox to look for it, which may take a few minutes. You can close this dialog at any time.");
        this.StateHasChanged();
    });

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

        var missingCount = this.shownKinds.Sum(kind => this.images.GetMissing(kind).Count);
        if (missingCount > 0)
            this.notices.Add($"{string.Format(T("Not loaded: {0}"), missingCount.CompactCount())} {this.failure}".TrimEnd());

        this.canTryAgain &= missingCount > 0;
        await this.OnImagesChosen.InvokeAsync(this.images.GetLoaded(this.shownKinds));
    }
}