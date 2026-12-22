namespace AIStudio.Tests.Components;

/// <summary>
/// Reads the markup of Razor sources for tests which check how components are used.
/// </summary>
internal static class RazorMarkup
{
    /// <summary>
    /// Finds the angle bracket which closes a tag.
    /// </summary>
    /// <remarks>
    /// An attribute value may hold an angle bracket of its own, e.g., in a lambda or a comparison, and the C# code
    /// inside its parentheses may hold strings with quotes, as @T("…") does. So the search skips attribute values,
    /// counts parentheses, and skips the strings inside them.
    /// </remarks>
    /// <param name="razor">The Razor source.</param>
    /// <param name="position">A position inside the tag, after its name.</param>
    /// <returns>The position of the closing angle bracket.</returns>
    public static int TagEnd(string razor, int position)
    {
        var depth = 0;
        var isInsideValue = false;
        for (; position < razor.Length; position++)
        {
            var character = razor[position];
            if (depth > 0 && character == '"')
            {
                position = StringEnd(razor, position);
                continue;
            }

            switch (character)
            {
                case '(' or '[' or '{':
                    depth++;
                    break;

                case ')' or ']' or '}':
                    depth--;
                    break;

                case '"' when depth == 0:
                    isInsideValue = !isInsideValue;
                    break;

                case '>' when depth == 0 && !isInsideValue:
                    return position;
            }
        }

        throw new InvalidOperationException("A tag has no end.");
    }

    /// <summary>
    /// Finds the quote which closes a C# string, skipping escaped characters.
    /// </summary>
    private static int StringEnd(string razor, int openingQuote)
    {
        for (var position = openingQuote + 1; position < razor.Length; position++)
        {
            if (razor[position] == '\\')
                position++;
            else if (razor[position] == '"')
                return position;
        }

        throw new InvalidOperationException("A string inside a tag has no end.");
    }
}