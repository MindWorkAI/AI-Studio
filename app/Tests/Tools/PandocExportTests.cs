using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;

using AIStudio.Chat;
using AIStudio.Tests.Chat.Charts;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Services;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that Pandoc loads nothing which an answer names, and that nobody who opens its document does.
/// </summary>
/// <remarks>
/// Whether every export carries the filter is checked always. What the filter does is checked with the Pandoc of this
/// computer; without one, as on the servers of the pipeline, these tests are skipped.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed partial class PandocExportTests
{
    private const string PIXEL = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private readonly RustService rustService = new(new PandocTestRuntime());
    private string folder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.folder = Directory.CreateDirectory(Path.Join(TestHost.DATA_DIRECTORY, $"export größe 日本 {Guid.NewGuid():N}")).FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    [OneTimeTearDown]
    public void DisposeRuntime() => this.rustService.Dispose();

    [TestCase(FileExportFormat.MICROSOFT_WORD)]
    [TestCase(FileExportFormat.OPEN_DOCUMENT_TEXT)]
    [TestCase(FileExportFormat.LATEX)]
    [TestCase(FileExportFormat.HTML)]
    public async Task EveryExportCarriesTheFilter(FileExportFormat format)
    {
        string filterPath;
        using (var filter = await PandocExportFilter.CreateAsync())
        {
            filterPath = filter.FilePath;
            var call = (await PandocExport.PrepareAsync(this.rustService, filter, this.TargetFile(format), format)).StartInfo;
            var option = call.ArgumentList.IndexOf("--lua-filter");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(option, Is.GreaterThanOrEqualTo(0));
                Assert.That(Path.Join(call.WorkingDirectory, call.ArgumentList[option + 1]), Is.EqualTo(filterPath));
                Assert.That(call.ArgumentList[option + 1], Does.Match("^[ -~]+$"), "On Windows, Pandoc opens a filter only by a name which every code page knows.");
                Assert.That(File.Exists(filterPath), Is.True);
            }
        }

        Assert.That(File.Exists(filterPath), Is.False);
    }

    [TestCase(FileExportFormat.MICROSOFT_WORD)]
    [TestCase(FileExportFormat.OPEN_DOCUMENT_TEXT)]
    [TestCase(FileExportFormat.LATEX)]
    [TestCase(FileExportFormat.HTML)]
    public async Task AnExportLoadsNothingFromTheWeb(FileExportFormat format)
    {
        using var server = new LoopbackWebServer();
        await this.ExportAsync(format, $"""
            ---
            title: 'A title ![title]({server.Address("/title")})'
            css: {server.Address("/css")}
            header-includes: '<script src="{server.Address("/header")}"></script>'
            ---

            An image ![web]({server.Address("/image")}), and [![inside]({server.Address("/inside")})](https://example.org/target).

            <img src="{server.Address("/html")}">

            | Table |
            |---|
            | ![cell]({server.Address("/cell")}) |

            A note.[^1]

            [^1]: ![note]({server.Address("/note")})
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(server.Requests, Is.Empty);
            Assert.That(Directory.EnumerateFiles(TestHost.DATA_DIRECTORY, "*.lua", SearchOption.AllDirectories), Is.Empty);
        }
    }

    [TestCase(FileExportFormat.MICROSOFT_WORD, "word/media/")]
    [TestCase(FileExportFormat.OPEN_DOCUMENT_TEXT, "Pictures/")]
    public async Task AnOfficeDocumentHoldsOnlyTheEmbeddedImages(FileExportFormat format, string imageFolder)
    {
        var localFile = Path.Join(this.folder, "secret.png");
        await File.WriteAllTextAsync(localFile, "The content of a local file");
        var document = await this.ExportAsync(format, $"""
            ![embedded]({PIXEL}) ![a local file](<{localFile}>) ![the same](<{new Uri(localFile)}>)
            """);

        await using var archive = await ZipFile.OpenReadAsync(document);
        var images = archive.Entries.Where(entry => entry.FullName.StartsWith(imageFolder, StringComparison.Ordinal) && entry.Length > 0).ToList();
        Assert.That(images, Has.Count.EqualTo(1));
        Assert.That(images[0].Length, Is.EqualTo(Convert.FromBase64String(PIXEL.Split(',')[1]).Length));
    }

    [Test]
    public async Task AWebPageRunsAndLoadsNothingOfTheAnswer()
    {
        var page = await this.ReadPageAsync("""
            ---
            title: 'A title <img src="https://attacker.example/title">'
            lang: 'de" onload="alert(1)'
            css: https://attacker.example/style.css
            header-includes: '<script>alert(1)</script>'
            ---

            <script>alert(1)</script>

            Line<br>break, H<sub>2</sub>O, <b onclick="alert(1)">bold</b>, and <a href="javascript:alert(1)">raw</a>.

            <img src=x onerror=alert(1)>
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TagsWhichLoadOrRun().Matches(page), Is.Empty);
            Assert.That(page, Does.Not.Contain("attacker.example/style.css"));
            Assert.That(page, Does.Contain("&lt;script&gt;alert(1)&lt;/script&gt;"));
            Assert.That(page, Does.Contain("Line<br>break"));
            Assert.That(page, Does.Contain("H<sub>2</sub>O"));
        }
    }

    [Test]
    public async Task AWebPageHoldsTheTableOfAChartButNoAnchor()
    {
        TestChart.Answer().TryGetExportMarkdown(out var markdown);

        var page = await this.ReadPageAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain($"<strong>{TestChart.TITLE}</strong>").And.Contain("<table"));
            Assert.That(page, Does.Not.Contain("aistudio-chart"));
        }
    }

    [Test]
    public async Task AWebPageDrawsItsFormulasItself()
    {
        var page = await this.ReadPageAsync("""
            A half is $\frac{1}{2}$.

            \[
            E = mc^2
            \]
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("<mfrac><mn>1</mn><mn>2</mn></mfrac>"));
            Assert.That(page, Does.Contain("display=\"block\""));
            Assert.That(TagsWhichLoadOrRun().Matches(page), Is.Empty);
        }
    }

    [TestCase(@"$\cancel{x}$", "updiagonalstrike")]
    [TestCase(@"$\bcancel{x}$", "downdiagonalstrike")]
    [TestCase(@"$\xcancel{x}$", "updiagonalstrike downdiagonalstrike")]
    [TestCase(@"$\boxed{x}$", "box")]
    public async Task AWebPageDrawsWhatEnclosesATerm(string markdown, string notation)
    {
        // Pandoc names the notation, and the style of the page has a rule for the very same one:
        var page = await this.ReadPageAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain($"<menclose notation=\"{notation}\">"));
            Assert.That(page.Split("</head>")[0], Does.Contain($"menclose[notation=\"{notation}\"]"));
        }
    }

    [TestCase("$x + 1$")]
    [TestCase("---\nheader-includes: '<style>body { display: none; }</style>'\n---\n\n$x$")]
    public async Task AWebPageGetsNoFurtherStyle(string markdown)
    {
        var page = await this.ReadPageAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Not.Contain("menclose"));
            Assert.That(page, Does.Not.Contain("display: none"));
        }
    }

    [TestCase(@"$\text{<img src=x onerror=alert(1)>}$")]
    [TestCase(@"$\text{</math><script>alert(1)</script>}$")]
    [TestCase(@"$\text{</annotation></semantics></math><img src=https://attacker.example/a>}$")]
    [TestCase(@"$\href{javascript:alert(1)}{x}$")]
    [TestCase(@"$\unknown{<script>alert(1)</script>}$", Description = "A formula which Pandoc does not know stays LaTeX.")]
    public async Task AFormulaRunsAndLoadsNothingInAWebPage(string markdown)
    {
        var page = await this.ReadPageAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TagsWhichLoadOrRun().Matches(page), Is.Empty);
            Assert.That(page, Does.Not.Contain("href="));
        }
    }

    [Test]
    public async Task ACitationComesThroughAsItWas()
    {
        IList<Source> sources =
        [
            new("A survey", "https://example.org/abs/1", SourceOrigin.TOOL)
            {
                Reference = new()
                {
                    Title = @"C++11, ~~H~2~O~~, x^2^, a_b_c, *d*, :smile:, $5 and $6, \alpha, [e](f), {g} and $\mathcal{N}=4$",
                    Authors = ["1. A. Müller"],
                    AuthorCount = 1,
                    Doi = "10.1002/(SICI)1097-4571(199806)49:8<693::AID-ASI4>3.0.CO;2-O",
                    License = "https://creativecommons.org/licenses/by/4.0/",
                },
            },
        ];

        var page = await this.ReadPageAsync(sources.ToExportMarkdown());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain(">A survey</a><br />"));
            Assert.That(page, Does.Contain(@"1. A. Müller. C++11, ~~H~2~O~~, x^2^, a_b_c, *d*, :smile:, $5 and $6, \alpha, [e](f), {g} and <math"));
            Assert.That(page, Does.Contain("href=\"https://doi.org/10.1002/(SICI)1097-4571(199806)49:8%3C693::AID-ASI4%3E3.0.CO;2-O\""));
            Assert.That(page, Does.Contain("<a href=\"https://creativecommons.org/licenses/by/4.0/\">CC BY 4.0</a>"));
        }
    }

    [TestCase("![A *picture*](https://example.org/a.png)", "<a href=\"https://example.org/a.png\">A <em>picture</em> (example.org)</a>")]
    [TestCase("![](https://example.org/a.png)", "<a href=\"https://example.org/a.png\">https://example.org/a.png</a>")]
    [TestCase("![A picture](HTTPS://example.org/a.png)", "<a href=\"HTTPS://example.org/a.png\">A picture (example.org)</a>")]
    [TestCase("![A picture][a]\n\n[a]: https://example.org/a.png", "<a href=\"https://example.org/a.png\">A picture (example.org)</a>")]
    [TestCase("![A picture](https://known.example:443@Example.org:8080/a.png)", ">A picture (example.org)</a>")]
    [TestCase("![A picture](https://example.org&#92;@known.example/a.png)", ">A picture (example.org)</a>")]
    [TestCase("![A picture](https://größe.example/日本.png)", ">A picture (größe.example)</a>")]
    [TestCase("![A picture](https://ŁÓDŹ.example/a.png)", ">A picture (łódź.example)</a>")]
    [TestCase("![A picture](https://[2001:db8::1]:443/a.png)", ">A picture ([2001:db8::1])</a>")]
    [TestCase("![A picture](https:///example.org/a.png)", "<p>A picture</p>")]
    [TestCase("[![A picture](https://example.org/a.png)](https://example.org/b)", "<a href=\"https://example.org/b\">A picture</a>")]
    [TestCase("![A [link](https://example.org/b)](https://example.org/a.png)", "<a href=\"https://example.org/a.png\">A link (example.org)</a>")]
    [TestCase("![größe 日本](local.png)", "<p>größe 日本</p>")]
    [TestCase("![A picture](//example.org/a.png)", "<p>A picture</p>")]
    [TestCase("![A picture](file:///tmp/a.png)", "<p>A picture</p>")]
    [TestCase("![A page](data:text/html,x)", "<p>A page</p>")]
    [TestCase("[A link](javascript:alert(1))", "<p>A link</p>")]
    [TestCase("[A link](JavaScript:alert(1))", "<p>A link</p>")]
    [TestCase("[A link](java&#9;script:alert(1))", "<p>A link</p>")]
    [TestCase("[A link](docs/a.md)", "<p>A link</p>")]
    [TestCase("[A link](#section)", "<a href=\"#section\">A link</a>")]
    [TestCase("[A file](file:///tmp/a.pdf#page=3)", "<a href=\"file:///tmp/a.pdf#page=3\">A file</a>")]
    [TestCase("[Mail](mailto:a@example.org), [phone](tel:+49123)", "<a href=\"mailto:a@example.org\">Mail</a>, <a href=\"tel:+49123\">phone</a>")]
    [TestCase("<https://example.org/auto>", ">https://example.org/auto</a>")]
    public async Task ImagesAndLinksFollowTheRules(string markdown, string expected)
    {
        var page = await this.ReadPageAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain(expected));
            Assert.That(page, Does.Not.Contain("<img"));
        }
    }

    [TestCase(FileExportFormat.MICROSOFT_WORD, "word/document.xml", "<w:br />")]
    [TestCase(FileExportFormat.OPEN_DOCUMENT_TEXT, "content.xml", "<text:line-break />")]
    public async Task ALineBreakInACellStaysOne(FileExportFormat format, string part, string lineBreak)
    {
        var content = await this.ReadPartAsync(format, part, """
            | A<br>B | C |
            |---|---|
            | größe<br/>日本 | **one <BR /> two** |

            three<br>
            four
            """);

        var text = Tags().Replace(content.Replace(lineBreak, "|"), string.Empty);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("A|B"));
            Assert.That(text, Does.Contain("größe|日本"));
            Assert.That(text, Does.Contain("one|two"));
            Assert.That(text, Does.Contain("three|four"));
        }
    }

    [Test]
    public async Task ALineBreakInACellStaysOneInALatexDocument()
    {
        var document = await this.ReadLatexAsync("""
            | A | B |
            |---|---|
            | one<br>two | 3 |

            three<br>four
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document, Does.Not.Contain("onetwo"));
            Assert.That(document, Does.Contain("one").And.Contain("two"));
            Assert.That(document, Does.Contain(@"three\\ four"));
        }
    }

    [TestCase($"![A picture]({PIXEL})")]
    [TestCase($"[![A picture]({PIXEL})](https://example.org/b)")]
    public async Task AnEmbeddedImageStays(string markdown) => Assert.That(await this.ReadPageAsync(markdown), Does.Contain($"src=\"{PIXEL}\""));

    [TestCase(@"$\input{/etc/passwd}$", @"\input")]
    [TestCase(@"$$\input /etc/passwd$$", @"\input")]
    [TestCase(@"$x \\\input{/etc/passwd}$", @"\input", Description = "Behind a line break of the formula.")]
    [TestCase(@"$\begin{input}{/etc/passwd}\end{input}$", @"\begin{input}", Description = "An environment runs the command of its name.")]
    [TestCase(@"$\begin{\iffalse\fi input}{/etc/passwd}$", @"\begin{\iffalse")]
    [TestCase(@"$\def\x{input}\begin\x{/etc/passwd}$", @"\begin\x")]
    [TestCase(@"$\csname input\endcsname{/etc/passwd}$", @"\csname")]
    [TestCase(@"$\UseName{input}{/etc/passwd}$", @"\UseName")]
    [TestCase("$^^5cinput{/etc/passwd}$", "^^5cinput", Description = "TeX reads ^^5c as a backslash.")]
    [TestCase(@"$\catcode`!=0 !input{/etc/passwd}$", @"\catcode")]
    [TestCase(@"$\immediate\write18{id}$", @"\write")]
    [TestCase(@"$\directlua{os.execute('id')}$", @"\directlua")]
    [TestCase(@"$\text{\includegraphics{/tmp/a.png}}$", @"\includegraphics")]
    [TestCase(@"$\text{\href{https://attacker.example}{x}}$", @"\href")]
    [TestCase("---\ntitle: '$\\input{/etc/passwd}$'\n---\n\nText", @"\input")]
    public async Task AFormulaReachesNothingBeyondALatexDocument(string markdown, string command)
    {
        var document = await this.ReadLatexAsync(markdown);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document, Does.Not.Contain(command));
            Assert.That(document, Does.Contain(@"\texttt{"), "The formula stays readable as text.");
        }
    }

    [TestCase("$E = mc^2$", @"\(E = mc^2\)")]
    [TestCase(@"$\begin{pmatrix} 1 \\ 2 \end{pmatrix}$", @"\(\begin{pmatrix} 1 \\ 2 \end{pmatrix}\)")]
    [TestCase(@"$\begin{align*} a &= b \\ c &= d \end{align*}$", @"\begin{align*} a &= b \\ c &= d \end{align*}")]
    [TestCase(@"$\text{the input } x \\url$", @"\(\text{the input } x \\url\)", Description = "Words are no commands.")]
    public async Task AnyOtherFormulaStaysInALatexDocument(string markdown, string expected) => Assert.That(await this.ReadLatexAsync(markdown), Does.Contain(expected));

    [TestCase(@"$\ce{H2O}$", @"\usepackage[version=4]{mhchem}")]
    [TestCase(@"$\ket{\psi}$", @"\usepackage{braket}")]
    [TestCase(@"$\ketbra{a}{b}$", @"\providecommand{\ketbra}")]
    [TestCase(@"$\cancelto{0}{x}$", @"\usepackage{cancel}", Description = "Pandoc itself loads the package only for the other commands.")]
    [TestCase(@"$a \coloneqq b$", @"\usepackage{mathtools}")]
    [TestCase(@"$\begin{pmatrix*}[r] 1 & -2 \end{pmatrix*}$", @"\usepackage{mathtools}")]
    [TestCase(@"$a \\\coloneqq b$", @"\usepackage{mathtools}", Description = "Behind a line break of the formula.")]
    [TestCase(@"$a \xlongequal{x} b$", @"\usepackage{extpfeil}")]
    [TestCase(@"$\begin{CD} A @>a>> B \end{CD}$", @"\usepackage{amscd}")]
    [TestCase(@"$\mathscr{L}$", @"\usepackage{mathrsfs}")]
    [TestCase(@"$20\,\degree$", @"\providecommand{\degree}")]
    [TestCase(@"$a \lt b$", @"\providecommand{\lt}{<}")]
    [TestCase(@"$\enclose{circle}{x}$", @"\providecommand{\enclose}")]
    [TestCase(@"$\color{ForestGreen} x$", @"\documentclass[ dvipsnames]{article}")]
    [TestCase(@"$\textcolor{DarkGreen}{x}$", @"\providecolor{DarkGreen}{HTML}{006400}")]
    [TestCase("---\ntitle: '$\\ce{H2O}$'\n---\n\nText", @"\usepackage[version=4]{mhchem}")]
    public async Task ALatexDocumentLoadsWhatItsFormulasNeed(string markdown, string expected)
    {
        var preamble = (await this.ReadLatexAsync(markdown)).Split(@"\begin{document}")[0];
        Assert.That(preamble, Does.Contain(expected));
    }

    [Test]
    public async Task ALatexDocumentLoadsNothingWithoutNeed()
    {
        var document = await this.ReadLatexAsync(@"The formula $a \\ce = b$, the code `$\ce{H2O}$`, and the words \ket and mathtools.");

        using (Assert.EnterMultipleScope())
        {
            foreach (var preamble in PandocFormulaRules.LATEX_SUPPORT.Select(support => support.Preamble).Where(preamble => preamble.Length > 0))
                Assert.That(document, Does.Not.Contain(preamble.ReplaceLineEndings(" ")));

            Assert.That(document, Does.Not.Contain("dvipsnames"));
            Assert.That(document, Does.Not.Contain("providecolor"));
        }
    }

    [Test]
    public async Task AnAnswerAddsNothingToThePreambleOfALatexDocument()
    {
        var document = await this.ReadLatexAsync("""
            ---
            header-includes: '\input{/etc/passwd}'
            classoption: 'twocolumn'
            ---

            $\color{ForestGreen}{\ce{H2O}}$
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document, Does.Contain("{mhchem}"));
            Assert.That(document, Does.Contain("dvipsnames"));
            Assert.That(document, Does.Not.Contain("passwd"));
            Assert.That(document, Does.Not.Contain("twocolumn"));
        }
    }

    [TestCase(@"$\color{#ff0000} x$", @"\(\color{hexFF0000} x\)")]
    [TestCase(@"$\fcolorbox{red}{#0a0}{x}$", @"\(\fcolorbox{red}{hex00AA00}{x}\)")]
    [TestCase(@"$\unicode{xE4}\unicode{228}$", @"\(\text{ä}\text{ä}\)")]
    [TestCase(@"$\unicode{x5C}input$", @"\(\unicode{x5C}input\)", Description = "A backslash would make a command of the word.")]
    [TestCase(@"$\ce{CuSO4·5H2O}$", @"\(\ce{CuSO4*5H2O}\)")]
    [TestCase(@"$\ce{CO3^{2−} ⇌ X}$", @"\(\ce{CO3^{2-} <=> X}\)")]
    [TestCase(@"$\ce{A ->[80 °C] B}$", @"\(\ce{A ->[80 $^{\circ}$C] B}\)")]
    [TestCase(@"$\ce{A ->[\pu{80 °C}] B}$", @"\(\ce{A ->[{\mathrm{80\,{}^{\circ}C}}] B}\)")]
    [TestCase(@"$\pu{8.314 J mol-1 K-1}$", @"\({\mathrm{8.314\,J\,mol^{-1}\,K^{-1}}}\)")]
    [TestCase(@"$\pu{1.2e-3 kJ//mol}$", @"\({\mathrm{1.2\cdot 10^{-3}\,kJ/mol}}\)")]
    [TestCase(@"$$a \tag{1}$$", @"\[a \tag{1}\]", Description = "LaTeX numbers equations itself.")]
    [TestCase(@"$a \\pu{b}$", @"\(a \\pu{b}\)", Description = "Behind a line break, the letters are no command.")]
    [TestCase(@"$\hat{\bm{s}}_t = \bm\alpha$", @"\(\hat{\boldsymbol{s}}_t = \boldsymbol\alpha\)")]
    [TestCase(@"$x \in \R \and y \in \Z$", @"\(x \in \mathbb{R} \land y \in \mathbb{Z}\)")]
    [TestCase(@"$\mathds{1} + \mathbbm 1 + \mathbb{1} + \mathds{E}$", @"\(\mathbf{1} + \mathbf 1 + \mathbf{1} + \mathbb{E}\)", Description = "The font behind the command has no digits.")]
    [TestCase(@"$a \\R \\bm{x}$", @"\(a \\R \\bm{x}\)", Description = "Behind a line break, the letters are no command.")]
    [TestCase(@"$\newcommand{\R}{x} \R$", @"\(\newcommand{\R}{x} \R\)", Description = "The formula says itself what it means.")]
    public async Task ALatexDocumentGetsWhatLatexCanTypeset(string markdown, string expected) => Assert.That(await this.ReadLatexAsync(markdown), Does.Contain(expected));

    [TestCase("\\[\nE = mc^2\n\\]", @"\[E = mc^2\]")]
    [TestCase("```latex\nE = mc^2\n```", @"\[E = mc^2\]")]
    [TestCase("$$\na\n+ b\n\n- c\n$$", @"\[a + b - c\]")]
    [TestCase("1. First:\n   \\[\n   a\n   \\]\n2. Second", @"\item First: \[a\] \item Second")]
    [TestCase("$$\n\\begin{align}\na &= b\n\\end{align}\n$$", @"\begin{align} a &= b \end{align}")]
    [TestCase("\\[\n\\input{/etc/passwd}\n\\]", @"\texttt{\textbackslash{}input\{/etc/passwd\}}", Description = "The formula goes through the same checks as any other.")]
    public async Task AFormulaOnLinesOfItsOwnIsAFormula(string markdown, string expected) => Assert.That(await this.ReadLatexAsync(markdown), Does.Contain(expected));

    [TestCase(@"\ket{\psi} + \ket\phi + \ket 0", @"{\left|\psi\right\rangle} + {\left|\phi\right\rangle} + {\left|0\right\rangle}")]
    [TestCase(@"\bra{\phi}\hat{H}\ket{\psi}", @"{\left\langle \phi\right|}\hat{H}{\left|\psi\right\rangle}")]
    [TestCase(@"\braket{\phi|\psi}", @"{\left\langle \phi\middle|\psi\right\rangle}")]
    [TestCase(@"\Braket{a|\frac{|b|}{2}|c}", @"{\left\langle a\middle|\frac{|b|}{2}\middle|c\right\rangle}")]
    [TestCase(@"\ketbra{a}{b}", @"{\left|a\right\rangle\left\langle b\right|}")]
    [TestCase(@"\Set{x | |x| < 1}", @"{\left\{x \,\middle|\, |x| < 1\right\}}")]
    [TestCase(@"\textcolor{red}{x}", @"{\color{red} {x}}")]
    [TestCase(@"\textcolor{#ff0000}{x} + \color[HTML]{FF0000} y", "{ {x}} + y")]
    [TestCase(@"20\,\degree", @"20\,\mathrm{°}")]
    [TestCase(@"A \xrightleftharpoons[k_2]{k_1} B", @"A \underset{k_2}{\overset{k_1}{\rightleftharpoons}} B")]
    [TestCase(@"a \xlongequal{x} b", @"a \overset{x}{=} b")]
    [TestCase(@"\pu{8.314 J mol-1 K-1}", @"{\mathrm{8.314\,J\,mol^{-1}\,K^{-1}}}")]
    [TestCase(@"\pu{25 °C}", @"{\mathrm{25\,°C}}")]
    [TestCase(@"20\,^\circ C", "20\\,{\\text{\u200B}}^\\circ C", Description = "Word shows an empty box where nothing stands before an exponent.")]
    [TestCase("{}^{14}_{6}C", "{\\text{\u200B}}^{14}_{6}C")]
    [TestCase("x^2_1", "x^2_1")]
    [TestCase(@"a \not\mid b", @"a \nmid b")]
    [TestCase(@"E = mc^2 \tag{1}", @"E = mc^2 \qquad\text{(1)}", Description = "Pandoc would drop the number.")]
    [TestCase(@"E = mc^2 \tag*{A–日本}", @"E = mc^2 \qquad\text{A–日本}")]
    [TestCase(@"\begin{align} a &= b \tag{1a} \\ c &= d \tag 2 \end{align}", @"\begin{align} a &= b \qquad\text{(1a)} \\ c &= d \qquad\text{(2)} \end{align}")]
    [TestCase(@"\begin{matrix} \ket{a} \\\ket{b} \end{matrix}", @"\begin{matrix} {\left|a\right\rangle} \\{\left|b\right\rangle} \end{matrix}")]
    [TestCase(@"\hat{\bm{s}}_t + \bm\alpha", @"\hat{\boldsymbol{s}}_t + \boldsymbol\alpha")]
    [TestCase(@"\sgn(x) \in \Complex \and \mathds{1}", @"\operatorname{sgn}(x) \in \mathbb{C} \land \mathbb{1}")]
    [TestCase(@"{\footnotesize \Gamma\left(\NVar{z}\right)}", @"{ \Gamma\left({z}\right)}")]
    [TestCase(@"\frac{1}{2}", @"\frac{1}{2}", Description = "Pandoc understands it as it is.")]
    [TestCase(@"\ce{2H2 + O2 -> 2H2O}", @"{2\,\mathrm{H}_{2} + \mathrm{O}_{2} \longrightarrow 2\,\mathrm{H}_{2}\mathrm{O}}")]
    [TestCase(@"\ce{SO4^2- + Ba^{2+} -> BaSO4 v}", @"{\mathrm{SO}_{4}^{2-} + \mathrm{Ba}^{2+} \longrightarrow \mathrm{BaSO}_{4}\downarrow }")]
    [TestCase(@"\ce{CO2 ^}", @"{\mathrm{CO}_{2}\uparrow }")]
    [TestCase(@"\ce{H+ + OH-}", @"{\mathrm{H}^{+} + \mathrm{OH}^{-}}", Description = "The same sign is a charge, or it adds.")]
    [TestCase(@"\ce{[Cu(NH3)4]^2+}", @"{[\mathrm{Cu}(\mathrm{NH}_{3})_{4}]^{2+}}")]
    [TestCase(@"\ce{A ->[H2SO4][80 °C] B}", @"{\mathrm{A} \underset{\text{80 °C}}{\overset{{\mathrm{H}_{2}\mathrm{SO}_{4}}}{\longrightarrow}} \mathrm{B}}")]
    [TestCase(@"\ce{A <=> B}", @"{\mathrm{A} \rightleftharpoons \mathrm{B}}")]
    [TestCase(@"\ce{^{14}_{6}C}", "{{\\text{\u200B}}^{14}_{6}\\mathrm{C}}")]
    [TestCase(@"\ce{CuSO4·5H2O}", @"{\mathrm{CuSO}_{4}\cdot 5\,\mathrm{H}_{2}\mathrm{O}}")]
    [TestCase(@"\ce{CH3-CH=O}", @"{\mathrm{CH}_{3}{-}\mathrm{CH}{=}\mathrm{O}}")]
    [TestCase(@"\ce{HC#CH}", @"{\mathrm{HC}{\equiv}\mathrm{CH}}")]
    [TestCase(@"\ce{1/2 O2}", @"{\frac{1}{2}\,\mathrm{O}_{2}}")]
    [TestCase(@"\ce{NaCl(aq)}", @"{\mathrm{NaCl}\mathrm{(aq)}}")]
    [TestCase(@"\ce{CH3^.}", @"{\mathrm{CH}_{3}^{\bullet }}")]
    public async Task AFormulaBecomesOneWhichPandocUnderstands(string formula, string expected)
    {
        // Next to the formula, MathML holds the LaTeX which Pandoc read:
        var page = WebUtility.HtmlDecode(await this.ReadPageAsync($"${formula}$"));
        Assert.That(Whitespace().Replace(page, " "), Does.Contain($"""<annotation encoding="application/x-tex">{expected}</annotation>"""));
    }

    [TestCase(@"\ket{\unknown{x}} + \textcolor{red}{y}")]
    [TestCase(@"\ket")]
    [TestCase(@"\ce{A\bond{...}B}")]
    [TestCase(@"\ce{H2O} + \ce{CH3-2}", Description = "A formula which is half translated would only confuse.")]
    public async Task AFormulaWhichPandocDoesNotUnderstandStaysAsItWas(string formula)
    {
        var page = WebUtility.HtmlDecode(await this.ReadPageAsync($"${formula}$"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain(formula));
            Assert.That(page, Does.Not.Contain("<math"));
        }
    }

    [TestCase(FileExportFormat.MICROSOFT_WORD, "word/document.xml", "<m:oMath>")]
    [TestCase(FileExportFormat.OPEN_DOCUMENT_TEXT, "Formula-0/content.xml", "<math")]
    public async Task AnOfficeDocumentHoldsRealFormulas(FileExportFormat format, string part, string expected)
    {
        var content = await this.ReadPartAsync(format, part, """
            \[
            \ket{\psi} = \textcolor{red}{\alpha}\ket{0} + \beta\ket{1}, \ce{H2O <=> H+ + OH-}
            \]
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(content, Does.Contain(expected));
            Assert.That(content, Does.Contain("⟩"));
            Assert.That(content, Does.Contain("⇌"));
            Assert.That(content, Does.Not.Contain(@"\ket"));
            Assert.That(content, Does.Not.Contain(@"\ce"));
        }
    }

    [TestCase(@"\ce{SO4^2- + X}", "2−")]
    [TestCase(@"\ce{CH3-OH}", "−")]
    [TestCase(@"\ce{Zn | Zn^2+}", "|")]
    [TestCase(@"\ce{CO2 ^}", "↑")]
    [TestCase(@"\ce{A <=>[k_1] B}", "⇌")]
    [TestCase(@"\pu{kJ/mol}", "/")]
    [TestCase(@"\mathrm{Na}^+ + x", "+")]
    [TestCase(@"\braket{a|b}", "⟨")]
    [TestCase("|x|", "|")]
    [TestCase(@"\left.\frac{df}{dx}\right|_{x=0}", "|")]
    [TestCase(@"\Bigl|\frac{a}{b}\Bigr|", "|")]
    [TestCase(@"P(A \mid B)", "|")]
    [TestCase(@"\text{P|Q}", "P|Q", Description = "Text stays in one piece.")]
    [TestCase(@"\left\|v\right\|", "‖")]
    [TestCase(@"\begin{vmatrix} a & b \\ c & d \end{vmatrix}", "|")]
    [TestCase(@"\begin{array}{c|c} a & |b| \end{array}", "|")]
    [TestCase(@"|\psi\rangle", "⟩")]
    [TestCase(@"25\,\mathrm{km/h}", "/")]
    public async Task AnOpenDocumentFileHoldsSignsAsText(string formula, string sign)
    {
        // LibreOffice shows a question mark upside down for many a sign which is an operator:
        var content = await this.ReadPartAsync(FileExportFormat.OPEN_DOCUMENT_TEXT, "Formula-0/content.xml", $"${formula}$");
        Assert.That(content, Does.Match($"<mtext[^>]*>{Regex.Escape(sign)}</mtext>"));
    }

    private async Task<string> ReadPartAsync(FileExportFormat format, string part, string markdown)
    {
        await using var archive = await ZipFile.OpenReadAsync(await this.ExportAsync(format, markdown));
        using var reader = new StreamReader(await archive.GetEntry(part)!.OpenAsync());
        return await reader.ReadToEndAsync();
    }

    /// <summary>
    /// Exports an answer as a LaTeX document, with every line break and indentation of its text read as one space.
    /// </summary>
    private async Task<string> ReadLatexAsync(string markdown) => Whitespace().Replace(await File.ReadAllTextAsync(await this.ExportAsync(FileExportFormat.LATEX, markdown)), " ");

    /// <summary>
    /// Exports an answer as a web page, with every line break of its text read as a space.
    /// </summary>
    private async Task<string> ReadPageAsync(string markdown) => (await File.ReadAllTextAsync(await this.ExportAsync(FileExportFormat.HTML, markdown))).ReplaceLineEndings(" ");

    private async Task<string> ExportAsync(FileExportFormat format, string markdown)
    {
        await this.IgnoreWithoutPandocAsync();
        var target = this.TargetFile(format);
        Assert.That(await PandocExport.ConvertAsync(this.rustService, markdown, target, format), Is.True);
        return target;
    }

    private string TargetFile(FileExportFormat format) => Path.Join(this.folder, $"answer.{format.PandocOutputFormat}");

    private async Task IgnoreWithoutPandocAsync()
    {
        using var filter = await PandocExportFilter.CreateAsync();
        var executable = (await PandocExport.PrepareAsync(this.rustService, filter, this.TargetFile(FileExportFormat.HTML), FileExportFormat.HTML)).StartInfo.FileName;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(executable, "--version") { RedirectStandardOutput = true, UseShellExecute = false })!;
            await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
        }
        catch (Win32Exception)
        {
            Assert.Ignore("This computer has no Pandoc.");
        }
    }

    /// <summary>
    /// Finds what makes a browser load or run something: an image, a script, a style sheet, a frame, a handler of an
    /// event, or a link which runs code.
    /// </summary>
    [GeneratedRegex("""<(img|script|link|iframe|object|embed)\b|<[^>]*\son\w+=|<[^>]*href="javascript:""", RegexOptions.IgnoreCase)]
    private static partial Regex TagsWhichLoadOrRun();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}