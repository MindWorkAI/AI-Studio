using System.Text;

namespace AIStudio.Tools.Word;

/// <summary>
/// Reads the instruction of a Word field, e.g., <c>DOCPROPERTY "Checked by" \* MERGEFORMAT</c>.
/// </summary>
internal static class WordFieldInstruction
{
    /// <summary>
    /// Splits an instruction into its words, keeping a text in quotation marks together without the marks.
    /// </summary>
    /// <param name="instruction">The instruction.</param>
    /// <returns>The words, in their order.</returns>
    public static List<string> TokensOf(string instruction)
    {
        var tokens = new List<string>();
        var token = new StringBuilder();
        var isQuoted = false;
        foreach (var character in instruction)
        {
            if (character is '"')
            {
                isQuoted = !isQuoted;
                continue;
            }

            if (char.IsWhiteSpace(character) && !isQuoted)
            {
                if (token.Length > 0)
                    tokens.Add(token.ToString());

                token.Clear();
                continue;
            }

            token.Append(character);
        }

        if (token.Length > 0)
            tokens.Add(token.ToString());

        return tokens;
    }

    /// <summary>
    /// Returns the value of a switch of an instruction, e.g., the picture of a date after <c>\@</c>.
    /// </summary>
    /// <param name="instruction">The instruction.</param>
    /// <param name="name">The switch, e.g., <c>\@</c>.</param>
    /// <returns>The value; empty when the instruction states none.</returns>
    public static string SwitchOf(string instruction, string name)
    {
        var tokens = TokensOf(instruction);
        var index = tokens.FindIndex(token => string.Equals(token, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < tokens.Count ? tokens[index + 1] : string.Empty;
    }
}