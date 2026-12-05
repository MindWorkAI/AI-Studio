namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// A value the lab suggests for an empty field of a form, which the person takes over or dismisses.
/// </summary>
/// <param name="Field">The field.</param>
/// <param name="Value">The value as the form stores it, such as the ID of the option chosen.</param>
public sealed record BflFieldSuggestion(BflFieldDefinition Field, string Value)
{
    /// <summary>
    /// Gets the text which shows the suggestion: the label of the option for a field with a choice, else the value.
    /// </summary>
    public string Text => this.Field.Options.FirstOrDefault(option => string.Equals(option.Id, this.Value, StringComparison.Ordinal))?.Label ?? this.Value;
}