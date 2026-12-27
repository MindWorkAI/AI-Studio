namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// A file of the user whose content the Files tools cannot read: one in a format the runtime does not read, a protected
/// or damaged one, one without a text layer, or one above a size limit.
/// </summary>
/// <remarks>
/// An expected outcome of reading the files of the user rather than something going wrong, so ToolExecutor logs it as a
/// warning, without a stack trace. Derived from InvalidOperationException, as WebDocumentUnreadableException is. The
/// message states only what kept the tool from reading the file and names no path, since it reaches the model.
/// </remarks>
/// <param name="message">What kept the tool from reading the file, in English, for the model.</param>
public sealed class FileUnreadableException(string message) : InvalidOperationException(message);