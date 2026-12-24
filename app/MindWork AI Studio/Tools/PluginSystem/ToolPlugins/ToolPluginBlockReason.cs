namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One reason why a tool plugin may not be used.
/// </summary>
/// <remarks>
/// The reason keeps what it is about instead of a finished text, since it is decided once and shown
/// later, maybe in another language.
/// </remarks>
/// <param name="Kind">The kind of the reason.</param>
/// <param name="Subject">What the reason is about: the key of a permission or the namespace; empty when the plugin as a whole is meant.</param>
/// <param name="Detail">What belongs to it: the kind of the permission, what its policy says, or the name of the other plugin; empty when there is nothing to add.</param>
public sealed record ToolPluginBlockReason(ToolPluginBlockReasonKind Kind, string Subject = "", string Detail = "")
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginBlockReason).Namespace, nameof(ToolPluginBlockReason));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolPluginBlockReason).Namespace, nameof(ToolPluginBlockReason));

    /// <summary>
    /// Describes the reason to the user, in the language of the app.
    /// </summary>
    public string Describe() => this.Kind switch
    {
        ToolPluginBlockReasonKind.ONLY_APPROVED_PLUGINS => TA("Your organization only allows approved tool plugins."),
        ToolPluginBlockReasonKind.PERMISSION_KIND_NOT_ALLOWED => string.Format(TA("The permission '{0}' is of the kind '{1}', which is not allowed for tool plugins you installed yourself."), this.Subject, this.Detail),
        ToolPluginBlockReasonKind.PERMISSION_AGAINST_POLICY => string.Format(TB("The permission '{0}' is not allowed: {1}"), this.Subject, this.Detail),
        ToolPluginBlockReasonKind.NAMESPACE_OF_APP => string.Format(TB("AI Studio uses the namespace '{0}' for tools of its own. The plugin needs another namespace."), this.Subject),
        ToolPluginBlockReasonKind.NAMESPACE_OF_ORGANIZATION => string.Format(TA("The plugin '{1}' of your organization uses the namespace '{0}' as well and takes precedence."), this.Subject, this.Detail),
        ToolPluginBlockReasonKind.NAMESPACE_CONFLICT => string.Format(TA("The plugin '{1}' uses the namespace '{0}' as well, so AI Studio uses neither of them. Please remove one of the two plugins."), this.Subject, this.Detail),

        _ => TB("The plugin may not be used."),
    };
}