namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// What a search for scientific literature looks for, checked and independent of any database.
/// </summary>
internal sealed record PublicationQuery
{
    /// <summary>
    /// The words which a publication has to hold, all of them. A term with spaces is a phrase, whose words stand next to
    /// each other in this order.
    /// </summary>
    /// <remarks>
    /// The terms hold no quotation marks and no operators, but any other sign, such as in "C++" or "(2,1)". A database whose
    /// query language gives such a sign a meaning has to escape it.
    /// </remarks>
    public required IReadOnlyList<string> Terms { get; init; }

    /// <summary>
    /// The name of an author, the given name first, or null for the publications of everybody.
    /// </summary>
    public string? Author { get; init; }

    /// <summary>
    /// The first year of the period, or null when it is open.
    /// </summary>
    public int? FromYear { get; init; }

    /// <summary>
    /// The last year of the period, or null when it is open.
    /// </summary>
    public int? ToYear { get; init; }

    /// <summary>
    /// Which publications come first.
    /// </summary>
    public required PublicationSort Sort { get; init; }

    /// <summary>
    /// The page of the results, counted from 1.
    /// </summary>
    public int Page { get; init; } = 1;

    /// <summary>
    /// How many publications a page holds.
    /// </summary>
    public required int PageSize { get; init; }
}