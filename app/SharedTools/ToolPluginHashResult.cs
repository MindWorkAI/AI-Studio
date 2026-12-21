namespace SharedTools;

/// <summary>
/// The hash of a tool plugin, together with the hash of each of its files.
/// </summary>
/// <param name="Hash">The hash over all files, see ToolPluginHash.</param>
/// <param name="FileHashes">The SHA-256 of the content of each file, by its relative path, as hexadecimal digits in uppercase.</param>
public sealed record ToolPluginHashResult(string Hash, IReadOnlyDictionary<string, string> FileHashes);