using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Renderers;
using Markdig.Syntax;

namespace AIStudio.Chat;

/// <summary>
/// Hands the formulas within the text of a chat over to MathJax which MudMarkdown cannot show, see InlineFormula.
/// </summary>
/// <remarks>
/// Only the chat runs the script which typesets them, see chat-math.js. Anywhere else, such a formula would stay as the
/// model wrote it, so this extension belongs to the pipeline of the chat alone.
/// </remarks>
internal sealed class MathJaxFormulaExtension : IMarkdownExtension
{
    /// <inheritdoc />
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        // Setting up the same builder twice must not run the replacement twice:
        pipeline.DocumentProcessed -= ReplaceFormulas;
        pipeline.DocumentProcessed += ReplaceFormulas;
    }

    /// <inheritdoc />
    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    private static void ReplaceFormulas(MarkdownDocument document)
    {
        foreach (var formula in document.Descendants<MathInline>().Where(formula => InlineFormula.NeedsMathJax(formula.Content.AsSpan())).ToList())
            formula.ReplaceBy(new MathJaxFormulaInline(formula.Content.ToString(), formula.DelimiterCount > 1) { Span = formula.Span });
    }
}