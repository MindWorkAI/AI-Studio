using AIStudio.Chat;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks which formulas within a text go to MathJax, and which ones MudMarkdown sets itself.
/// </summary>
/// <remarks>
/// MarkdownRenderingTests check that MudMarkdown knows every command which stays with it.
/// </remarks>
[TestFixture]
public sealed class InlineFormulaTests
{
    [TestCase(@"\ce{2 H2 + O2 -> 2 H2O}")]
    [TestCase(@"\frac{\cancel{x} y}{\cancel{x}}", Description = "The unknown command stands inside a known one.")]
    [TestCase(@"\textcolor{red}{x}")]
    [TestCase(@"H \ket{\psi} = E \ket{\psi}")]
    [TestCase(@"\begin{pmatrix} 1 & 0 \\ 0 & 1 \end{pmatrix}")]
    [TestCase(@"a \\ b", Description = "A line break is a command, too.")]
    [TestCase(@"\sum\limits_{i=1}^n i")]
    [TestCase(@"\left\{ x \,\middle|\, x > 0 \right\}")]
    [TestCase(@"\bigl( x \bigr)", Description = "MudMarkdown would ignore the size.")]
    [TestCase(@"a \bmod b", Description = "MudMarkdown would leave no space before the word.")]
    [TestCase(@"\boxed{\frac{a}{b}}", Description = "MudMarkdown would draw the frame through the fraction.")]
    [TestCase(@"a \not= b", Description = "MudMarkdown would leave no space around the sign.")]
    [TestCase(@"\mathrm{m^2}", Description = "MudMarkdown would show the text m^2.")]
    [TestCase(@"\mathrm{CO_2}")]
    [TestCase(@"\boldsymbol{\mu}")]
    [TestCase(@"\mathbf \mu")]
    [TestCase(@"\text{if $x > 0$}")]
    [TestCase(@"\operatorname*{arg\,max}_x f(x)")]
    [TestCase(@"\operatorname*{argmax}_x f(x)")]
    [TestCase(@"{\rm d}x", Description = "MudMarkdown would apply the command to one letter only.")]
    [TestCase(@"x\", Description = "A backslash without a command.")]
    public void AFormulaWhichMudMarkdownCannotShowNeedsMathJax(string formula)
    {
        Assert.That(InlineFormula.NeedsMathJax(formula), Is.True);
    }

    [TestCase("")]
    [TestCase("E = mc^2")]
    [TestCase(@"\frac{a}{b} \cdot \sqrt[3]{x}")]
    [TestCase(@"\left\{ x \in \mathbb{R}^n \right\}")]
    [TestCase(@"\left\lvert x \right\rvert")]
    [TestCase(@"a \leqslant b \therefore c \nleq d")]
    [TestCase(@"\limsup_{n \to \infty} a_n")]
    [TestCase(@"A \Longrightarrow B")]
    [TestCase(@"\int_0^1 f(x)\,\mathrm{d}x")]
    [TestCase(@"x > 0 \text{ if } y < 0")]
    [TestCase(@"\text{für alle } n")]
    [TestCase(@"\mathbb R")]
    [TestCase(@"\operatorname{rank}(A)")]
    [TestCase(@"100\,\% \text{ of } 5\,\$")]
    [TestCase(@"\text{never closed")]
    public void AnyOtherFormulaStaysWithMudMarkdown(string formula)
    {
        Assert.That(InlineFormula.NeedsMathJax(formula), Is.False);
    }
}