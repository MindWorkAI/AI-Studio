using AIStudio.Components;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace AIStudio.Dialogs;

/// <summary>
/// Tells the user where a link of a mail leads, and lets them decide whether to open it.
/// </summary>
/// <remarks>
/// The button which opens the link is a link itself. So the runtime decides whether the address may
/// leave the window, as for every other link of the app.
/// </remarks>
public partial class OpenLinkDialog : MSGComponentBase
{
    private const long RIGHT_MOUSE_BUTTON = 2;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(OpenLinkDialog).Namespace, nameof(OpenLinkDialog));

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    /// <summary>
    /// Where the link leads.
    /// </summary>
    [Parameter]
    public MailLinkTarget Target { get; set; } = null!;

    private string Explanation => this.Target.Kind switch
    {
        MailLinkKind.MAIL => TA("This link writes a new mail in your mail program, addressed to:"),
        MailLinkKind.PHONE => TA("This link hands a phone number over to the program your system uses for calls:"),
        _ => TA("This link opens a page in your browser, from this server:"),
    };

    private void Close() => this.MudDialog.Cancel();

    private void CloseAfterClick(PointerEventArgs pointer)
    {
        if (pointer.Button is not RIGHT_MOUSE_BUTTON)
            this.Close();
    }

    private void CloseAfterKey(KeyboardEventArgs key)
    {
        if (key.Key is "Enter")
            this.Close();
    }

    /// <summary>
    /// Asks the user whether to open a link.
    /// </summary>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="target">Where the link leads.</param>
    public static async Task OpenDialogAsync(IDialogService dialogService, MailLinkTarget target)
    {
        var dialogParameters = new DialogParameters<OpenLinkDialog>
        {
            { x => x.Target, target },
        };

        var dialogReference = await dialogService.ShowAsync<OpenLinkDialog>(TB("Open this link?"), dialogParameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
    }
}