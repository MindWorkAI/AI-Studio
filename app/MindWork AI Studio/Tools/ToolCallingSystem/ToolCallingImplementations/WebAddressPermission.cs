namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// Under which rules Read Web Page may read an address a model asked for.
/// </summary>
/// <param name="Wiki">The configured wiki when the chat restricts where data may go; null without such a restriction, or when no wiki is configured.</param>
/// <param name="RedirectLimit">Where the request and its redirects may lead.</param>
/// <param name="IsPrivateHostAllowed">Whether a host matches the allowed private hosts of the settings.</param>
internal sealed record WebAddressPermission(Uri? Wiki, ReadWebPageTool.RedirectLimit RedirectLimit, Func<string, bool> IsPrivateHostAllowed);