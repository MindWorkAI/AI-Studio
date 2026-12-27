using AIStudio.Tools.PluginSystem.Assistants;
using AIStudio.Tools.PluginSystem.Assistants.DataModel;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.Dynamic;

/// <summary>
/// Shows a picture of an assistant plugin.
/// </summary>
/// <remarks>
/// A picture from the web appears as soon as AI Studio has loaded it. Until then, and when it is not available, the
/// assistant shows nothing in its place.
/// </remarks>
public partial class AssistantPicture : ComponentBase, IDisposable
{
    /// <summary>
    /// The picture as the plugin describes it.
    /// </summary>
    [Parameter, EditorRequired]
    public AssistantImage Image { get; set; } = null!;

    /// <summary>
    /// The directory of the plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public string PluginPath { get; set; } = string.Empty;

    /// <summary>
    /// The pictures this assistant has loaded so far, by the source which the plugin names.
    /// </summary>
    [Parameter, EditorRequired]
    public Dictionary<string, string> Cache { get; set; } = null!;

    [Inject]
    private ILogger<AssistantPicture> Logger { get; init; } = null!;

    private readonly CancellationTokenSource disposal = new();
    private string? requestedSource;
    private string source = string.Empty;

    private string PictureClass => string.IsNullOrWhiteSpace(this.Image.Class) ? "rounded-lg mb-2" : $"{this.Image.Class.Trim()} rounded-lg mb-2";

    #region Overrides of ComponentBase

    protected override async Task OnParametersSetAsync()
    {
        // Rendering the assistant anew sets the parameters again, which is no reason to load a picture anew:
        var requested = this.Image.Src;
        if (requested == this.requestedSource)
            return;

        this.requestedSource = requested;
        this.source = string.Empty;
        if (this.Cache.TryGetValue(requested, out var cached))
        {
            this.source = cached;
            return;
        }

        // Taken before the first await, since the component may be gone afterward:
        var token = this.disposal.Token;
        var loaded = this.Image.WebAddress is { } address
            ? await AssistantWebImages.LoadAsync(address, this.Logger, token)
            : this.Image.ResolveSource(this.PluginPath);

        if (loaded.Length is 0 || token.IsCancellationRequested)
            return;

        this.Cache[requested] = loaded;
        if (requested == this.requestedSource)
            this.source = loaded;
    }

    #endregion

    #region Implementation of IDisposable

    public void Dispose()
    {
        this.disposal.Cancel();
        this.disposal.Dispose();
    }

    #endregion
}