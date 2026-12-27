namespace AIStudio.Tools.Web;

/// <summary>
/// A document which an address returned, but whose text cannot be read: one in a format the runtime
/// does not read, a protected or damaged one, one without a text layer, or one above the size limit.
/// </summary>
/// <remarks>
/// An expected outcome of reading documents rather than something going wrong, so a search counts
/// it like a page without readable content instead of logging it as an error. Derived from
/// InvalidOperationException, as every other failure of reading a page is, so a caller which does
/// not tell them apart still gets its message. The message names neither an address nor a path,
/// because it reaches the model.
/// </remarks>
public sealed class WebDocumentUnreadableException(string message) : InvalidOperationException(message);