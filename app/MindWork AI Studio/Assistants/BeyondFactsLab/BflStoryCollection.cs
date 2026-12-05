using System.Text.Json.Serialization;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// The stories of the window "Another reality" of a preparation of the BeyondFacts Lab, stored as stories.json in the
/// folder of the step "Values and perspectives".
/// </summary>
/// <remarks>
/// Like the details of the step, the stories belong to the person: the lab deletes none on its own, starting the
/// conversation of the step over leaves them as they are, and they go when the person deletes them or the preparation.
/// </remarks>
public sealed class BflStoryCollection
{
    /// <summary>
    /// The version of the stored form this version of AI Studio writes. Raise it with every new property.
    /// </summary>
    public const int CURRENT_SCHEMA_VERSION = 1;

    /// <summary>
    /// Gets or sets the version of the stored form.
    /// </summary>
    public int SchemaVersion { get; set; } = CURRENT_SCHEMA_VERSION;

    /// <summary>
    /// Gets or sets the perspective in the field of the window: the one the person entered, the one the lab suggested,
    /// or the one of the last story, until the person changes it.
    /// </summary>
    public string PerspectiveDraft { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stories, in the order the lab told them.
    /// </summary>
    public List<BflStory> Stories { get; set; } = [];

    /// <summary>
    /// Gets the stories, the newest first.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<BflStory> NewestFirst => [.. this.Stories.OrderByDescending(story => story.CreatedAtUtc)];
}