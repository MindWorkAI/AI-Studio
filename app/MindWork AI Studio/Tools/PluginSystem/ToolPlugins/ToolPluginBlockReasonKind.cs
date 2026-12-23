namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Why a tool plugin may not be used.
/// </summary>
public enum ToolPluginBlockReasonKind
{
    /// <summary>
    /// The organization allows only tool plugins it deployed or approved.
    /// </summary>
    ONLY_APPROVED_PLUGINS,

    /// <summary>
    /// A permission is of a kind which plugins the user installed may not have.
    /// </summary>
    PERMISSION_KIND_NOT_ALLOWED,

    /// <summary>
    /// The policy of the capability which provides a permission does not allow it.
    /// </summary>
    PERMISSION_AGAINST_POLICY,

    /// <summary>
    /// The tools of AI Studio use the namespace for their settings.
    /// </summary>
    NAMESPACE_OF_APP,

    /// <summary>
    /// A plugin of the organization uses the same namespace and takes precedence.
    /// </summary>
    NAMESPACE_OF_ORGANIZATION,

    /// <summary>
    /// Another plugin with the same authority uses the same namespace, so neither of them may be used.
    /// </summary>
    NAMESPACE_CONFLICT,
}