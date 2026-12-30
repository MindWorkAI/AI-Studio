using HtmlAgilityPack;

// See WebPageContentExtractor: ParentNode returns null in practice.
// ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract

namespace AIStudio.Tools.Web;

/// <summary>
/// Turns the tables which only place a formula and its number into lines of text.
/// </summary>
/// <remarks>
/// LaTeXML, which writes the papers on arXiv and the Digital Library of Mathematical Functions, puts every numbered formula
/// into such a table, with empty cells as margins. In Markdown, it would be a table for a single formula, whose vertical
/// lines had to be written differently.
/// </remarks>
internal static class EquationTables
{
    private const string TABLE_CLASS = "ltx_eqn_table";
    private const string LEFT_ALIGNED_CLASS = "ltx_align_left";
    private const string RIGHT_ALIGNED_CLASS = "ltx_align_right";

    /// <summary>
    /// Replaces every such table below a node by one block for each of its rows.
    /// </summary>
    /// <param name="root">The node whose descendants are changed. Its formulas are standardized already.</param>
    public static void ReplaceWithLines(HtmlNode root)
    {
        foreach (var table in root.Descendants("table").Where(table => table.HasClass(TABLE_CLASS)).ToList())
        {
            if (table.ParentNode is not { } parent)
                continue;

            var lines = table.OwnerDocument.CreateElement("div");
            foreach (var row in table.Descendants("tr").Where(row => ReferenceEquals(row.Ancestors("table").First(), table)).ToList())
                lines.AppendChild(CreateLine(row));

            parent.ReplaceChild(lines, table);
        }
    }

    /// <summary>
    /// Creates the line for a row, in the order of its cells, e.g., the formula and behind it its number.
    /// </summary>
    private static HtmlNode CreateLine(HtmlNode row)
    {
        var line = row.OwnerDocument.CreateElement("div");
        WebPageFormula? formula = null;
        var endedLeftAligned = false;
        foreach (var cell in row.ChildNodes.Where(node => node.Name is "td" or "th").ToList())
        {
            var content = cell.ChildNodes.Where(node => node.NodeType is HtmlNodeType.Element || !string.IsNullOrWhiteSpace(node.InnerText)).ToList();
            if (content.Count is 0)
                continue;

            // LaTeX aligns the parts of a formula in cells of their own, such as its left and its right side:
            if (content is [var element] && WebPageFormula.FromElement(element) is { } part)
            {
                var beginsNextFormula = endedLeftAligned && cell.HasClass(RIGHT_ALIGNED_CLASS);
                formula = formula is null ? part with { IsDisplay = true } : formula.Append(part, beginsNextFormula);
                endedLeftAligned = cell.HasClass(LEFT_ALIGNED_CLASS);
                continue;
            }

            AppendFormula(line, formula);
            formula = null;
            foreach (var node in content)
                line.AppendChild(node);

            line.AppendChild(row.OwnerDocument.CreateTextNode(" "));
        }

        AppendFormula(line, formula);
        return line;
    }

    private static void AppendFormula(HtmlNode line, WebPageFormula? formula)
    {
        if (formula is null)
            return;

        line.AppendChild(formula.ToElement(line.OwnerDocument));
        line.AppendChild(line.OwnerDocument.CreateTextNode(" "));
    }
}