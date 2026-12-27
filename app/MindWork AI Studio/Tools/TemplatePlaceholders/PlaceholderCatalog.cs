using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// The placeholders of AI Studio which authors write into their document templates, e.g., <c>{{meeting.date}}</c>.
/// </summary>
/// <remarks>
/// <para>
/// The names are a contract with every template which uses them: they never change. General placeholders have no
/// prefix, e.g., "date" or "content"; those of a field have one, e.g., "meeting.start" or "invoice.number". The
/// singular of a prefix in ROW_COLLECTIONS, e.g., "agendaItem", names the fields of a table row which repeats for each
/// entry; the plural, e.g., "actionItems", stands for the whole list as one block.
/// </para>
/// <para>
/// The descriptions tell the model which fills a template what a placeholder holds, so they stay in English and are
/// never translated. The parts of this class hold the placeholders of one field each.
/// </para>
/// </remarks>
public static partial class PlaceholderCatalog
{
    /// <summary>
    /// The prefixes whose placeholders are the fields of a table row which repeats for each entry, e.g., an agenda item.
    /// </summary>
    public static readonly FrozenSet<string> ROW_COLLECTIONS = new[] { "agendaItem", "actionItem", "participant", "lineItem", "milestone", "risk", "revision" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// All placeholders, in the order of their fields.
    /// </summary>
    public static readonly IReadOnlyList<TemplatePlaceholder> CATALOG =
    [
        ..General(),
        ..Correspondence(),
        ..OrganizationAndPayment(),
        ..Meetings(),
        ..Reports(),
        ..Laboratory(),
        ..Business(),
        ..Legal(),
        ..Medical(),
        ..PublicSector(),
        ..Education(),
    ];

    private static readonly FrozenDictionary<string, TemplatePlaceholder> BY_NAME = CATALOG.ToFrozenDictionary(placeholder => placeholder.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Finds a placeholder by its name, regardless of letter case.
    /// </summary>
    /// <param name="name">The name, e.g., "meeting.date" or "Meeting.Date".</param>
    /// <param name="placeholder">The placeholder; null when the catalog has none of this name.</param>
    /// <returns>True when the catalog has the placeholder.</returns>
    public static bool TryFind(string name, [NotNullWhen(true)] out TemplatePlaceholder? placeholder) => BY_NAME.TryGetValue(name, out placeholder);

    /// <summary>
    /// Returns the row collection a placeholder belongs to, e.g., "agendaItem" for "agendaItem.actions".
    /// </summary>
    /// <param name="name">The name of the placeholder.</param>
    /// <returns>The prefix as ROW_COLLECTIONS spells it; null for a placeholder of no row collection.</returns>
    public static string? CollectionOf(string name)
    {
        var dot = name.IndexOf('.');
        if (dot <= 0)
            return null;

        return ROW_COLLECTIONS.TryGetValue(name[..dot], out var collection) ? collection : null;
    }

    private static TemplatePlaceholder Of(string name, TemplatePlaceholderKind kind, string description) => new(name, kind, description);
}