using System.Text.RegularExpressions;

using AIStudio.Tools.Web;

using HtmlAgilityPack;

// HtmlAgilityPack returns null for whatever a page does not hold, although its annotations deny it:
// ReSharper disable ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
// ReSharper disable NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// The text of a paper, read from its HTML version at arXiv.
/// </summary>
/// <remarks>
/// LaTeXML makes these pages out of the sources of the paper, so all of them are built alike, and their formulas hold the
/// LaTeX the authors wrote. The tools name the paper by what the API says about it. So the title and the block of the authors
/// go, and with that block the e-mail addresses, which no answer needs.
/// </remarks>
/// <param name="Markdown">The text of the paper in Markdown, with its formulas in LaTeX.</param>
/// <param name="License">The web address of the license, or null when the page names none which AI Studio knows.</param>
internal sealed partial record ArxivHtmlPaper(string Markdown, string? License)
{
    /// <summary>
    /// The license which most papers have. The page links it only to an overview of all licenses.
    /// </summary>
    private const string NONEXCLUSIVE_LICENSE = "https://arxiv.org/licenses/nonexclusive-distrib/1.0/";

    /// <summary>
    /// What the API tells better, the bar of the page, and the pictures nobody described: LaTeXML writes "Refer to caption"
    /// for each of them.
    /// </summary>
    private static readonly string UNWANTED_NODES = $"//h1[{HasClass("ltx_title_document")}] | //div[{HasClass("ltx_authors")}] | //*[@id='infobox'] | //img[@alt='Refer to caption']";

    /// <summary>
    /// How long a text within a picture is at least, for the picture to be a box around a text, such as a prompt or a theorem.
    /// The words in a drawing are shorter, and without the drawing, they say nothing.
    /// </summary>
    private const int LEAST_BOX_CHARACTERS = 100;

    /// <summary>
    /// Reads the page.
    /// </summary>
    /// <param name="html">The page, as arXiv sent it.</param>
    /// <param name="address">The address of the page.</param>
    /// <returns>The paper.</returns>
    /// <exception cref="InvalidOperationException">The page cannot be converted into Markdown.</exception>
    public static ArxivHtmlPaper Read(string html, Uri address)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var license = FindLicense(document);
        foreach (var node in NodesOf(document.DocumentNode, UNWANTED_NODES))
            node.Remove();

        foreach (var picture in NodesOf(document.DocumentNode, "//svg[.//foreignobject]"))
            UnpackBox(picture);

        foreach (var note in NodesOf(document.DocumentNode, $"//span[{HasClass("ltx_note")}]"))
            WriteFootnote(note);

        //
        // Every citation links to its entry in the list of references, and every "Figure 3" to the figure. Within the text of
        // a paper, these links lead nowhere, and their addresses would take more room than some of the sentences around them:
        //
        foreach (var link in NodesOf(document.DocumentNode, "//a[starts-with(@href, '#')]"))
            link.ParentNode.RemoveChild(link, keepGrandChildren: true);

        return new(WebPageContentExtractor.Extract(document, address).Markdown, license);
    }

    /// <summary>
    /// Puts the text of a box in place of the picture which LaTeXML makes of it.
    /// </summary>
    private static void UnpackBox(HtmlNode picture)
    {
        var texts = NodesOf(picture, ".//foreignobject");
        if (texts.All(text => text.InnerText.Trim().Length < LEAST_BOX_CHARACTERS))
            return;

        // LaTeXML sets even paragraphs as a part of the line, where the line breaks between them would get lost:
        for (var parent = picture.ParentNode; parent.Name is "span"; parent = parent.ParentNode)
            parent = ReplaceElement(parent, "div");

        foreach (var text in texts)
        {
            foreach (var part in NodesOf(text, $".//span[.//span[{HasClass("ltx_p")}]]"))
                ReplaceElement(part, "div");

            foreach (var paragraph in NodesOf(text, $".//span[{HasClass("ltx_p")}]"))
                ReplaceElement(paragraph, "p");

            var block = text.OwnerDocument.CreateElement("div");
            block.AppendChildren(text.ChildNodes);
            picture.ParentNode.InsertBefore(block, picture);
        }

        picture.Remove();
    }

    /// <summary>
    /// Writes a footnote in brackets where its number stands. The page shows it only once the mouse is there, and its text
    /// would otherwise run into the sentence.
    /// </summary>
    private static void WriteFootnote(HtmlNode note)
    {
        foreach (var mark in NodesOf(note, $".//*[{HasClass("ltx_note_mark")} or {HasClass("ltx_note_type")} or {HasClass("ltx_tag_note")}]"))
            mark.Remove();

        // A second mark of the same footnote has no text of its own:
        if (string.IsNullOrWhiteSpace(note.InnerText))
        {
            note.Remove();
            return;
        }

        note.PrependChild(note.OwnerDocument.CreateTextNode(" (Footnote: "));
        note.AppendChild(note.OwnerDocument.CreateTextNode(")"));
    }

    /// <summary>
    /// Puts a new element with the same content in place of another one.
    /// </summary>
    /// <remarks>
    /// Giving the element another name is not enough: a copy of it, such as the one which the extraction works on, has its
    /// first name again.
    /// </remarks>
    /// <returns>The new element.</returns>
    private static HtmlNode ReplaceElement(HtmlNode element, string name)
    {
        var replacement = element.OwnerDocument.CreateElement(name);
        replacement.AppendChildren(element.ChildNodes);
        element.ParentNode.ReplaceChild(replacement, element);
        return replacement;
    }

    private static IReadOnlyList<HtmlNode> NodesOf(HtmlNode node, string path) => node.SelectNodes(path)?.ToList() ?? [];

    // The elements have several classes, and the name of one may be the beginning of another:
    private static string HasClass(string name) => $"contains(concat(' ', normalize-space(@class), ' '), ' {name} ')";

    /// <summary>
    /// Finds the license of the paper.
    /// </summary>
    /// <remarks>
    /// The address goes to the model without passing the filter, so it has to look like one of the licenses arXiv offers.
    /// </remarks>
    private static string? FindLicense(HtmlDocument document)
    {
        if (document.GetElementbyId("license-tr") is not { } link)
            return null;

        var address = link.GetAttributeValue("href", string.Empty);
        if (LicenseAddressRegex().IsMatch(address))
            return address;

        return link.InnerText.Contains("perpetual non-exclusive license", StringComparison.OrdinalIgnoreCase) ? NONEXCLUSIVE_LICENSE : null;
    }

    [GeneratedRegex(@"\Ahttps?://(?:creativecommons\.org/(?:licenses|publicdomain)/[a-z-]{2,20}/[0-9.]{3,5}/?|arxiv\.org/licenses/[a-z-]{2,30}/[0-9.]{3,5}/?)\z")]
    private static partial Regex LicenseAddressRegex();
}