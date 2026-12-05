namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What a model writes about one part of the body of a Word template which takes the content, see DocumentRegion.
/// </summary>
public sealed record DocumentRegionAnswer
{
    public string? FirstBlock { get; set; }

    public string? LastBlock { get; set; }

    public string? Kind { get; set; }

    public string? Meaning { get; set; }

    public List<string>? Columns { get; set; }

    public int? HeaderRows { get; set; }

    public int? FooterRows { get; set; }
}