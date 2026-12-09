namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// From where the AI reads documents and how large they may be, as the settings of Read Web Page have it.
/// </summary>
/// <param name="Access">From where documents are read.</param>
/// <param name="MaxBytes">The largest document which is downloaded, in bytes.</param>
public readonly record struct WebDocumentSettings(DocumentAccess Access, long MaxBytes);