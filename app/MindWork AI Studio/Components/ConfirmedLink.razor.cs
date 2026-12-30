using AIStudio.Dialogs;
using AIStudio.Tools.Mail;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// A link of a mail, which asks before it opens and says where it leads.
/// </summary>
/// <remarks>
/// The element has no address of its own, so no click with a modifier key gets around the question.
/// </remarks>
public partial class ConfirmedLink : ComponentBase
{
    /// <summary>
    /// How much of the address the tooltip shows. The links of newsletters may be thousands of
    /// characters long, and the dialog shows all of them.
    /// </summary>
    private const int MAX_TOOLTIP_CHARACTERS = 200;

    /// <summary>
    /// Where the link leads.
    /// </summary>
    [Parameter]
    public MailLinkTarget Target { get; set; } = null!;

    /// <summary>
    /// What stands in the link, such as its text or an image.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    private string ShortAddress => this.Target.Address.Length > MAX_TOOLTIP_CHARACTERS ? $"{this.Target.Address[..MAX_TOOLTIP_CHARACTERS]}…" : this.Target.Address;

    private async Task AskAsync() => await OpenLinkDialog.OpenDialogAsync(this.DialogService, this.Target);
}