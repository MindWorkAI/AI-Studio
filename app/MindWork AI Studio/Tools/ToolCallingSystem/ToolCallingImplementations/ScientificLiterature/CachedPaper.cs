namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A paper whose full text lies in the cache.
/// </summary>
/// <param name="Publication">What its database says about it, unfiltered.</param>
/// <param name="License">The web address of its license, or null when its database does not say.</param>
/// <param name="FilePath">The file with the full text, whose extension names the format.</param>
internal sealed record CachedPaper(Publication Publication, string? License, string FilePath);