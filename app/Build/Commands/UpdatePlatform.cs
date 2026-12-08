namespace Build.Commands;

/// <summary>
/// The entry of one platform in the latest.json of a release.
/// </summary>
/// <param name="Name">The platform, as the updater of Tauri names it, e.g., windows-x86_64.</param>
/// <param name="Url">The address the updater downloads the update from, or null when the entry has none.</param>
/// <param name="Signature">The minisign signature of the update, base64-encoded, or null when the entry has none.</param>
public sealed record UpdatePlatform(string Name, string? Url, string? Signature);