using System.Text.Json.Serialization;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What the person entered into the form "Your details" of one step, stored as form.json in the folder of the step.
/// </summary>
/// <remarks>
/// The values are stored under the IDs of the fields of BflFieldCatalog. A value of a field this version does not
/// know, e.g., one a newer version added, stays as it is and is written back unchanged. Version 2 added the card sort,
/// version 3 the simulation.
/// </remarks>
public sealed class BflStepFormData
{
    /// <summary>
    /// The version of the stored form this version of AI Studio writes. Raise it with every new property.
    /// </summary>
    public const int CURRENT_SCHEMA_VERSION = 3;

    /// <summary>
    /// The character which separates the options of a field with several choices.
    /// </summary>
    private const char OPTION_SEPARATOR = ',';

    /// <summary>
    /// Gets or sets the version of the stored form.
    /// </summary>
    public int SchemaVersion { get; set; } = CURRENT_SCHEMA_VERSION;

    /// <summary>
    /// Gets or sets the values, by the IDs of their fields.
    /// </summary>
    public Dictionary<string, string> Values { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the card sort of the step "Values and perspectives", see BflCardSort.
    /// </summary>
    /// <remarks>
    /// Null for every other step, and until the person sorts a value there; the file then leaves it out.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BflCardSort? CardSort { get; set; }

    /// <summary>
    /// Gets or sets whom the chat of the step "Test situation" plays, see BflSimulation.
    /// </summary>
    /// <remarks>
    /// Null for every other step, and until the person chooses a mode there; the file then leaves it out.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BflSimulation? Simulation { get; set; }

    /// <summary>
    /// Gets the value of a field, or an empty string when the field has none.
    /// </summary>
    /// <param name="fieldId">The ID of the field.</param>
    public string Get(string fieldId) => this.Values.GetValueOrDefault(fieldId, string.Empty);

    /// <summary>
    /// Sets the value of a field; an empty value removes it.
    /// </summary>
    /// <param name="fieldId">The ID of the field.</param>
    /// <param name="value">The value.</param>
    public void Set(string fieldId, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            this.Values.Remove(fieldId);
        else
            this.Values[fieldId] = value;
    }

    /// <summary>
    /// Gets the options chosen in a field with several choices.
    /// </summary>
    /// <param name="fieldId">The ID of the field.</param>
    public IReadOnlySet<string> GetChoices(string fieldId) => ChoicesOf(this.Get(fieldId));

    /// <summary>
    /// Sets the options chosen in a field with several choices.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="optionIds">The IDs of the chosen options.</param>
    public void SetChoices(BflFieldDefinition field, IEnumerable<string> optionIds) => this.Set(field.Id, ValueOfChoices(field, optionIds));

    /// <summary>
    /// Gets the options chosen in the value of a field with several choices, as the form stores it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The IDs of the chosen options.</returns>
    public static IReadOnlySet<string> ChoicesOf(string value) => value.Split(OPTION_SEPARATOR, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Gets the value as the form stores it for options chosen in a field with several choices, e.g., for a
    /// suggestion.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="optionIds">The IDs of the chosen options; one the field does not know is left out.</param>
    /// <returns>The value, empty when no option is chosen.</returns>
    public static string ValueOfChoices(BflFieldDefinition field, IEnumerable<string> optionIds)
    {
        var chosen = optionIds.ToHashSet(StringComparer.Ordinal);

        // Stored in the order of the options, so that the same choice always gives the same value:
        return string.Join(OPTION_SEPARATOR, field.Options.Select(option => option.Id).Where(chosen.Contains));
    }
}