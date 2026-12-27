using System.Text;

using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// The help which shows users the placeholders of the catalog, next to their document templates: the catalog in areas of
/// related rows, and examples of templates which use them.
/// </summary>
/// <remarks>
/// <para>
/// The catalog describes each placeholder for the model, in English, which nobody translates. The help describes related
/// placeholders together, in words for users, which the language plugins translate. Every placeholder of the catalog
/// stands in exactly one row, and the parts of this class follow the parts of the catalog.
/// </para>
/// <para>
/// Areas and Examples build their texts anew with every call, so that a change of the language shows at once.
/// </para>
/// </remarks>
public static partial class PlaceholderHelp
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PlaceholderHelp).Namespace, nameof(PlaceholderHelp));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(PlaceholderHelp).Namespace, nameof(PlaceholderHelp));

    /// <summary>
    /// Returns the areas of the catalog with their rows, in the order of the catalog.
    /// </summary>
    public static IReadOnlyList<PlaceholderHelpArea> Areas() =>
    [
        new(TB("General"), General()),
        new(TB("Letters and contacts"), Correspondence()),
        new(TB("Organization and payment"), OrganizationAndPayment()),
        new(TB("Meetings and minutes"), Meetings()),
        new(TB("Reports, projects, and science"), Reports()),
        new(TB("Laboratory and experiments"), Laboratory()),
        new(TB("Quotes, orders, and invoices"), Business()),
        new(TB("Courts and contracts"), Legal()),
        new(TB("Medicine"), Medical()),
        new(TB("Security and public administration"), PublicSector()),
        new(TB("Business trips"), Trips()),
        new(TB("Universities and teaching"), Education()),
    ];

    /// <summary>
    /// Returns examples of templates which use placeholders, from simple to complex.
    /// </summary>
    public static IReadOnlyList<PlaceholderHelpExample> Examples() =>
    [
        new(
            """
            {{recipient.address}}
            {{place}}, {{date}}
            {{subject}}
            {{letter.salutation}}
            {{content}}
            {{letter.closing}}
            {{signatory.name}}
            """,
            TB("A letter, one paragraph per line: the address of the recipient takes as many lines as it has, place and date share a line, and {{content}} stands alone in its paragraph, where the text of the letter goes.")),

        new(
            TB("Meeting on {{meeting.date}} from {{meeting.start}} to {{meeting.end}}"),
            TB("Several placeholders within one sentence: AI Studio writes the date and the times in the language of the document, and the words around them stay.")),

        new(
            TB("Participants: {{meeting.participants}}"),
            TB("A list within a sentence separates its entries with commas. Alone in its paragraph, it shows one entry per line.")),

        new(
            TB("""
               Item                   | Tasks
               {{agendaItem.title}}   | {{agendaItem.actions}}
               {{agendaItem.content}} |
               """),
            TB("A table of minutes in a Word template, line by line, with | between its cells: a header row and one row whose left cell holds the title and the text of an agenda item, each in a paragraph of its own. AI Studio repeats this row for each agenda item and keeps the header row.")),

        new(
            TB("""
               Item                     | Quantity              | Price                  | Amount
               {{lineItem.description}} | {{lineItem.quantity}} | {{lineItem.unitPrice}} | {{lineItem.amount}}
               Net                      |                       |                        | {{total.net}}
               Tax                      |                       |                        | {{total.tax}}
               Total                    |                       |                        | {{total.gross}}
               """),
            TB("A table of an invoice in a Word template: AI Studio repeats the row of the items for each item, keeps the header row, and fills the rows of the totals below.")),

        new(
            "{{project.name}} · {{date}}",
            TA("A text box in the slide master of a PowerPoint template: every slide shows the name of the project and the date. The footer which you write in the Slide Assistant takes placeholders as well.")),

        new(
            "{{minutes.decisions}}",
            TB("The prompt text of a placeholder in a slide layout of PowerPoint, which shows until somebody types: when it is exactly one placeholder of AI Studio, the AI learns what this field of the layout is meant for.")),
    ];

    /// <summary>
    /// Returns the rows which match a search, in their areas; an area without such a row falls away.
    /// </summary>
    /// <param name="areas">The areas, e.g., from Areas.</param>
    /// <param name="search">What the user searches for: a name, with or without its braces, a word of a description, or the title of an area. Letter case does not matter.</param>
    /// <returns>All areas for an empty search; otherwise each area whose title matches, whole, and the matching rows of the others.</returns>
    public static IReadOnlyList<PlaceholderHelpArea> Filter(IReadOnlyList<PlaceholderHelpArea> areas, string search)
    {
        var term = search.Normalize(NormalizationForm.FormC).Trim().TrimStart('{').TrimEnd('}').Trim();
        if (term.Length is 0)
            return areas;

        var found = new List<PlaceholderHelpArea>();
        foreach (var area in areas)
        {
            if (area.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                found.Add(area);
                continue;
            }

            var rows = area.Rows.Where(row => row.Description.Contains(term, StringComparison.OrdinalIgnoreCase) || row.Placeholders.Any(placeholder => placeholder.Name.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
            if (rows.Count > 0)
                found.Add(area with { Rows = rows });
        }

        return found;
    }

    private static PlaceholderHelpRow Row(string description, params string[] names) => new(names.Select(PlaceholderOf).ToList(), description);

    private static TemplatePlaceholder PlaceholderOf(string name) => PlaceholderCatalog.TryFind(name, out var placeholder)
        ? placeholder
        : throw new InvalidOperationException($"The help names the placeholder '{name}', which the catalog does not know.");
}