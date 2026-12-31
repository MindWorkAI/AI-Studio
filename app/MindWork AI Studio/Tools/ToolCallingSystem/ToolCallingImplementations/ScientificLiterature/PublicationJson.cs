using System.Text.Json.Nodes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Writes publications into the result of a tool.
/// </summary>
internal static class PublicationJson
{
    /// <summary>
    /// The field with the ID, which names the publication to the tools.
    /// </summary>
    public const string ID_FIELD = "id";

    /// <summary>
    /// Everybody may read the full text.
    /// </summary>
    private const string ACCESS_OPEN = "open";

    /// <summary>
    /// Describes a publication for the model.
    /// </summary>
    /// <remarks>
    /// What the database does not know is left out, so that nobody takes an empty field for a fact.
    /// </remarks>
    /// <param name="filteredPublication">The publication, filtered for prompt injections.</param>
    /// <param name="databaseName">The database which found the publication.</param>
    public static JsonObject Describe(FilteredPublication filteredPublication, string databaseName)
    {
        var publication = filteredPublication.Publication;
        var json = new JsonObject
        {
            [ID_FIELD] = publication.Id,
            ["title"] = publication.Title,
            ["authors"] = CreateArray(publication.Authors),
        };

        if (filteredPublication.AuthorCount > publication.Authors.Count)
            json["author_count"] = filteredPublication.AuthorCount;

        if (publication.Year is not null)
            json["year"] = publication.Year;

        if (publication.Venue is not null)
            json["venue"] = publication.Venue;

        if (publication.Doi is not null)
            json["doi"] = publication.Doi;

        json["preprint"] = publication.IsPreprint;

        // Everything the databases of today hold is open. One with other texts has to tell the access of each publication:
        json["access"] = ACCESS_OPEN;
        json["url"] = publication.Address;
        if (publication.Abstract.Length > 0)
            json["abstract"] = publication.Abstract;

        json["found_in"] = CreateArray([databaseName]);
        return json;
    }

    private static JsonArray CreateArray(IEnumerable<string> values) => new([..values.Select(value => JsonValue.Create(value))]);
}