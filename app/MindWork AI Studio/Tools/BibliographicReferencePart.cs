namespace AIStudio.Tools;

/// <summary>
/// A part of a citation: plain text, or a link such as a DOI.
/// </summary>
/// <param name="Text">What the reader sees, with the spaces around it.</param>
/// <param name="Address">The web address the part leads to, or null for plain text. It is encoded and always starts with http or https.</param>
public readonly record struct BibliographicReferencePart(string Text, string? Address = null);