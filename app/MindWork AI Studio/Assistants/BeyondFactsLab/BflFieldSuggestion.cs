namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// A value the lab suggests for an empty field of a form, which the person takes over or dismisses.
/// </summary>
/// <param name="Field">The field.</param>
/// <param name="Value">The value as the form stores it, such as the ID of the option chosen.</param>
public sealed record BflFieldSuggestion(BflFieldDefinition Field, string Value)
{
    /// <summary>
    /// Gets whether this version can show the suggestion: one for a field with a choice names only options the field
    /// knows, at least one of them.
    /// </summary>
    /// <remarks>
    /// An option this version does not know, e.g., one a newer version added, has no label to show.
    /// </remarks>
    public bool IsKnown => this.Field.Kind switch
    {
        BflFieldKind.CHOICE => this.Field.Options.Any(option => string.Equals(option.Id, this.Value, StringComparison.Ordinal)),
        BflFieldKind.MULTI_CHOICE => BflStepFormData.ChoicesOf(this.Value) is { Count: > 0 } chosen && chosen.All(id => this.Field.Options.Any(option => string.Equals(option.Id, id, StringComparison.Ordinal))),

        _ => true,
    };

    /// <summary>
    /// Gets the text which shows the suggestion: the labels of the options for a field with a choice, else the value.
    /// </summary>
    public string Text
    {
        get
        {
            if (!this.Field.Kind.HasOptions)
                return this.Value;

            var chosen = BflStepFormData.ChoicesOf(this.Value);
            return string.Join(", ", this.Field.Options.Where(option => chosen.Contains(option.Id)).Select(option => option.Label));
        }
    }
}