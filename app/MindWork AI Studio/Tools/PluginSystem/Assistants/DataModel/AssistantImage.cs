namespace AIStudio.Tools.PluginSystem.Assistants.DataModel;

/// <summary>
/// A picture which an assistant plugin shows: one of its own files, one embedded into the plugin, or one from the web.
/// </summary>
public sealed class AssistantImage : AssistantComponentBase
{
    private const string PLUGIN_SCHEME = "plugin://";
    private const string DATA_SCHEME = "data:";

    public override AssistantComponentType Type => AssistantComponentType.IMAGE;
    public override Dictionary<string, object> Props { get; set; } = new();
    public override List<IAssistantComponent> Children { get; set; } = new();

    public string Src
    {
        get => AssistantComponentPropHelper.ReadString(this.Props, nameof(this.Src));
        set => AssistantComponentPropHelper.WriteString(this.Props, nameof(this.Src), value);
    }

    public string Alt
    {
        get => AssistantComponentPropHelper.ReadString(this.Props, nameof(this.Alt));
        set => AssistantComponentPropHelper.WriteString(this.Props, nameof(this.Alt), value);
    }

    public string Caption
    {
        get => AssistantComponentPropHelper.ReadString(this.Props, nameof(this.Caption));
        set => AssistantComponentPropHelper.WriteString(this.Props, nameof(this.Caption), value);
    }

    public string Class
    {
        get => AssistantComponentPropHelper.ReadString(this.Props, nameof(this.Class));
        set => AssistantComponentPropHelper.WriteString(this.Props, nameof(this.Class), value);
    }

    public string Style
    {
        get => AssistantComponentPropHelper.ReadString(this.Props, nameof(this.Style));
        set => AssistantComponentPropHelper.WriteString(this.Props, nameof(this.Style), value);
    }

    /// <summary>
    /// The address of a picture from the web, or null when the picture comes with the plugin.
    /// </summary>
    /// <remarks>
    /// The window of the app loads nothing from the web, so AI Studio loads such a picture itself, see AssistantWebImages.
    /// </remarks>
    public Uri? WebAddress => Uri.TryCreate(this.Src, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps) ? address : null;

    /// <summary>
    /// Gets a picture which comes with the plugin as a data URI.
    /// </summary>
    /// <remarks>
    /// A plugin shows only its own files: a path which leads out of its directory, by its text or through a link, names no picture.
    /// </remarks>
    /// <param name="pluginPath">The directory of the plugin.</param>
    /// <returns>The data URI, or an empty string when there is no such picture or when it comes from the web.</returns>
    public string ResolveSource(string pluginPath)
    {
        if (string.IsNullOrWhiteSpace(this.Src))
            return string.Empty;

        var resolved = this.Src;

        if (resolved.StartsWith(PLUGIN_SCHEME, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pluginPath))
        {
            var relative = resolved[PLUGIN_SCHEME.Length..].TrimStart('/', '\\');
            if (!PathTools.TryResolveInsideDirectory(pluginPath, relative, out var filePath, out _) || !File.Exists(filePath))
                return string.Empty;

            var mime = GetImageMimeType(filePath);
            var data = Convert.ToBase64String(File.ReadAllBytes(filePath));
            return $"data:{mime};base64,{data}";
        }

        return resolved.StartsWith(DATA_SCHEME, StringComparison.OrdinalIgnoreCase) ? resolved : string.Empty;
    }

    private static string GetImageMimeType(string path)
    {
        var extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return extension switch
        {
            "svg" => "image/svg+xml",
            "png" => "image/png",
            "jpg" => "image/jpeg",
            "jpeg" => "image/jpeg",
            "gif" => "image/gif",
            "webp" => "image/webp",
            "bmp" => "image/bmp",
            _ => "image/png",
        };
    }
}
