namespace AIStudio.Tools.Word;

/// <summary>
/// The paragraph style and the numbering of the template which a list takes, see MarkdownWordLists.
/// </summary>
/// <param name="StyleId">The ID of the paragraph style of the items.</param>
/// <param name="TemplateInstance">The numbering instance of the template which the list takes; null for a numbering of its own.</param>
internal readonly record struct WordListLook(string StyleId, int? TemplateInstance);