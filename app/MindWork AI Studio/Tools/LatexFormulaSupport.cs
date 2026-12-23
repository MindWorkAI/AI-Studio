namespace AIStudio.Tools;

/// <summary>
/// What a LaTeX document needs for some of the formulas which the chat shows, see PandocFormulaRules.
/// </summary>
/// <param name="Extension">The extension of MathJax which brings the commands into the chat, as chat-math.js names it; empty for MathJax itself.</param>
/// <param name="Names">The commands and environments which need it, without a backslash and with a space between them.</param>
/// <param name="Preamble">The lines for the preamble of the document; empty when Pandoc writes all it takes.</param>
/// <param name="ClassOption">The option for the class of the document, which LaTeX hands on to every package; empty for none.</param>
internal sealed record LatexFormulaSupport(string Extension, string Names, string Preamble, string ClassOption = "");