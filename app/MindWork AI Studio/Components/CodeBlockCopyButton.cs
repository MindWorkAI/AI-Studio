using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace AIStudio.Components;

/// <summary>
/// The copy button in the header of a code block or a formula, see CodeBlockHeader: a quiet icon
/// button like the other buttons of a message, which confirms for a moment after a click.
/// </summary>
/// <remarks>
/// It copies through the clipboard service of the app, the native clipboard of the runtime. The
/// header replaces the copy button of MudBlazor.Markdown, which HighlightedMarkdown switches off.
/// </remarks>
public sealed class CodeBlockCopyButton : ComponentBase
{
    private const string CSS_CLASS = "icon-button-compact";

    private static readonly TimeSpan CONFIRMATION_DURATION = TimeSpan.FromSeconds(1.25);

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(CodeBlockCopyButton).Namespace, nameof(CodeBlockCopyButton));

    /// <summary>
    /// The code to copy.
    /// </summary>
    [Parameter]
    public string Text { get; set; } = string.Empty;

    [Inject]
    private IMudMarkdownClipboardService ClipboardService { get; init; } = null!;

    private bool isCopied;

    #region Overrides of ComponentBase

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        //
        // Under the pointer, the button names what it does:
        //
        if (!this.isCopied)
        {
            builder.OpenComponent<MudTooltip>(0);
            builder.AddComponentParameter(1, nameof(MudTooltip.Text), TB("Copy"));
            builder.AddComponentParameter(2, nameof(MudTooltip.Placement), Placement.Top);
            builder.AddComponentParameter(3, nameof(MudTooltip.ChildContent), (RenderFragment)(content =>
            {
                content.OpenComponent<MudIconButton>(0);
                content.AddComponentParameter(1, nameof(MudIconButton.OnClick), EventCallback.Factory.Create<MouseEventArgs>(this, this.CopyAsync));
                content.AddComponentParameter(2, nameof(MudIconButton.Class), CSS_CLASS);
                content.AddComponentParameter(3, nameof(MudIconButton.Icon), AppIcons.COPY);
                content.AddComponentParameter(4, nameof(MudIconButton.Size), Size.Small);
                content.CloseComponent();
            }));

            builder.CloseComponent();
            return;
        }

        //
        // After a click, a check mark takes the place of the icon for a moment, and a tooltip of its
        // own confirms by itself. Its other sequence numbers make it a new tooltip, which does not
        // inherit the open state of the one before:
        //
        builder.OpenComponent<MudTooltip>(10);
        builder.AddComponentParameter(11, nameof(MudTooltip.Text), TB("Copied!"));
        builder.AddComponentParameter(12, nameof(MudTooltip.Placement), Placement.Top);
        builder.AddComponentParameter(13, nameof(MudTooltip.Visible), true);
        builder.AddComponentParameter(14, nameof(MudTooltip.ShowOnClick), false);
        builder.AddComponentParameter(15, nameof(MudTooltip.ShowOnFocus), false);
        builder.AddComponentParameter(16, nameof(MudTooltip.ShowOnHover), false);
        builder.AddComponentParameter(17, nameof(MudTooltip.ChildContent), (RenderFragment)(content =>
        {
            content.OpenComponent<MudIconButton>(0);
            content.AddComponentParameter(1, nameof(MudIconButton.Class), CSS_CLASS);
            content.AddComponentParameter(2, nameof(MudIconButton.Icon), AppIcons.COPIED);
            content.AddComponentParameter(3, nameof(MudIconButton.Color), Color.Success);
            content.AddComponentParameter(4, nameof(MudIconButton.Size), Size.Small);
            content.CloseComponent();
        }));

        builder.CloseComponent();
    }

    #endregion

    private async Task CopyAsync()
    {
        if (string.IsNullOrEmpty(this.Text))
            return;

        await this.ClipboardService.CopyToClipboardAsync(this.Text);

        this.isCopied = true;
        this.StateHasChanged();
        await Task.Delay(CONFIRMATION_DURATION);

        this.isCopied = false;
        this.StateHasChanged();
    }
}