using AIStudio.Settings;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// A document template which the tools may fill, under the name by which the model knows it.
/// </summary>
/// <param name="Name">The name, which no other template has, see FillableDocumentTemplates.Of.</param>
/// <param name="Template">The template. The model never learns the path of its file.</param>
internal sealed record NamedDocumentTemplate(string Name, DocumentTemplate Template);