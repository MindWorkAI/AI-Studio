namespace AIStudio.Tools.Word;

/// <summary>
/// What reading a Word template yields: the outline for a model, and where its places lie in the document.
/// </summary>
/// <param name="Outline">The outline.</param>
/// <param name="Map">Where the slots and blocks of the outline lie.</param>
internal sealed record WordTemplateReading(WordTemplateOutline Outline, WordTemplateMap Map);