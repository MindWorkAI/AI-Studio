namespace AIStudio.Tools.Word;

/// <summary>
/// What goes into one slot of a Word template.
/// </summary>
/// <param name="Text">The text of the value, its lines separated by line breaks; for a date, the date as the export shows it; empty for blocks.</param>
/// <param name="IsChecked">Whether a check box is checked; null for any other slot.</param>
/// <param name="Date">The date of a slot which takes one; null for any other slot.</param>
/// <param name="Blocks">The blocks of the content or those written anew, in their order, for a slot which takes the content itself; empty for any other.</param>
public sealed record WordSlotFill(string Text, bool? IsChecked, DateOnly? Date, IReadOnlyList<WordBlockReference> Blocks);