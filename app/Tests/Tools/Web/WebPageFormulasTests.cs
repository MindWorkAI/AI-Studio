using AIStudio.Tools.Web;

using HtmlAgilityPack;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks that the formulas of a page reach the model as LaTeX.
/// </summary>
/// <remarks>
/// The HTML is shortened from what the named sites send. Every other text of a page gets a backslash in front of an
/// asterisk or an underscore, which would change what a formula says.
/// </remarks>
[TestFixture]
public sealed class WebPageFormulasTests
{
    private static readonly Uri PAGE_URL = new("https://example.org/formulas");

    private static string ExtractMarkdown(string body)
    {
        var document = new HtmlDocument();
        document.LoadHtml($"<html><body><main>{body}</main></body></html>");
        return WebPageContentExtractor.Extract(document, PAGE_URL).Markdown;
    }

    [TestCase("""<p>Let <span class="math-container">$x_1*x_2*x_3$</span> be a product.</p>""", @"Let \(x_1*x_2*x_3\) be a product.", TestName = "{m}(Stack Exchange, within a sentence)")]
    [TestCase("""<p><span class="math-container">$$\sum_{i=1}^n x_i &lt; 5$$</span></p>""", @"\[\sum_{i=1}^n x_i < 5\]", TestName = "{m}(Stack Exchange, on a line of its own)")]
    [TestCase("""<p>The value <span class="mathjax-tex">\(\alpha _i*\beta _i\)</span> grows.</p>""", @"The value \(\alpha _i*\beta _i\) grows.", TestName = "{m}(Springer)")]
    [TestCase("""<div class="math notranslate nohighlight">\[a_1 = b_2\]</div>""", @"\[a_1 = b_2\]", TestName = "{m}(Sphinx)")]
    [TestCase("""<p>So <span class="math inline">\(a_1^2\)</span> grows.</p>""", @"So \(a_1^2\) grows.", TestName = "{m}(Pandoc)")]
    public void AFormulaBetweenItsSignsStaysAsItIs(string html, string expected) => Assert.That(ExtractMarkdown(html), Is.EqualTo(expected));

    /// <summary>
    /// Up to version 6.3.1, ReverseMarkdown took every class with these letters in it for a formula.
    /// </summary>
    [TestCase("""<p>A <span class="mathematics">subject</span> for all.</p>""", "A subject for all.", TestName = "{m}(no signs)")]
    [TestCase("""<p><span class="math-note">$a$ and $b$</span></p>""", "$a$ and $b$", TestName = "{m}(two formulas)")]
    [TestCase("""<p><span class="math-price">$5</span></p>""", "$5", TestName = "{m}(a price)")]
    [TestCase("""<div class="math-section"><p>Größe 日本</p></div>""", "Größe 日本", TestName = "{m}(a section)")]
    public void AClassAloneMakesNoFormula(string html, string expected) => Assert.That(ExtractMarkdown(html), Is.EqualTo(expected));
}