using System.Globalization;
using System.Text;

using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using M = DocumentFormat.OpenXml.Math;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Finds the numbers with which an answer numbers its headings itself, e.g., "1. Introduction", and takes them out of
/// headings which a template numbers anyway.
/// </summary>
/// <remarks>
/// A number of a heading is a number of an outline with dots, e.g., "1.", "1.2", or "1.2.3.", or a number, a roman
/// number, or a single letter which ends with a period or a parenthesis, e.g., "1)", "IV.", or "a)", followed by a
/// space and the text of the heading. A number without a period, e.g., in "2026 in review" or "10 reasons", is part
/// of the text, and so is a first part of more than three digits, e.g., the year in "2026. A review".
///
/// A heading may also start with a date, e.g., "10. June". So a number counts only when the answer numbers its
/// headings as a whole: at least half of its headings start with a number, and one of them with the first one, such
/// as 1, I, or A.
/// </remarks>
internal static class WordHeadingNumbers
{
    /// <summary>
    /// How many digits the first part of a number takes at most, so that a year stays part of the text.
    /// </summary>
    private const int MAX_DIGITS = 3;

    /// <summary>
    /// Stands for a formula in the text of a heading: the text goes on there, but a number within the formula, e.g.,
    /// "1.", is none of the heading. Unicode has this character for an object within a text.
    /// </summary>
    private const char FORMULA = '\uFFFC';

    /// <summary>
    /// The roman numbers which a heading may start with, from 1 to 50, in capitals.
    /// </summary>
    private static readonly string[] ROMAN_NUMBERS = [..Enumerable.Range(1, 50).Select(RomanOf)];

    /// <summary>
    /// Determines whether an answer numbers its headings itself.
    /// </summary>
    /// <param name="headings">The headings of the answer.</param>
    /// <returns>True when at least half of them start with a number, and one of them with the first one, e.g., "1.".</returns>
    public static bool AreNumbered(IReadOnlyCollection<HeadingBlock> headings)
    {
        var numbered = 0;
        var startsCounting = false;
        foreach (var heading in headings)
        {
            if (LengthOfLeadingNumber(TextOf(heading.Inline), out var isFirst) is 0)
                continue;

            numbered++;
            startsCounting |= isFirst;
        }

        return startsCounting && numbered * 2 >= headings.Count;
    }

    /// <summary>
    /// Returns how many characters the number a text starts with takes, together with the spaces after it.
    /// </summary>
    /// <param name="text">The text, e.g., of a heading.</param>
    /// <returns>The length; 0 when the text starts with no number of a heading, or when nothing follows the number.</returns>
    public static int LengthOfLeadingNumber(string text) => LengthOfLeadingNumber(text, out _);

    /// <summary>
    /// Takes the number a heading starts with out of its runs, together with the spaces after it.
    /// </summary>
    /// <param name="heading">The paragraph of the heading.</param>
    public static void RemoveLeadingNumber(W.Paragraph heading)
    {
        var texts = heading.Descendants<W.Text>().ToList();
        var remaining = LengthOfLeadingNumber(string.Concat(heading.Descendants().Select(element => element switch
        {
            W.Text text => text.Text,
            M.OfficeMath => FORMULA.ToString(),

            _ => string.Empty,
        })));

        foreach (var text in texts)
        {
            if (remaining is 0)
                break;

            var cut = Math.Min(remaining, text.Text.Length);
            text.Text = text.Text[cut..];
            remaining -= cut;
            if (text.Text.Length > 0)
                continue;

            // A run which held nothing but the number goes along with it:
            var run = text.Parent as W.Run;
            text.Remove();
            if (run is not null && run.ChildElements.All(child => child is W.RunProperties))
                run.Remove();
        }
    }

    private static int LengthOfLeadingNumber(string text, out bool isFirst)
    {
        var length = LengthOfOutlineNumber(text, out isFirst);
        if (length is 0)
            length = LengthOfRomanNumber(text, out isFirst);

        if (length is 0)
            length = LengthOfLetter(text, out isFirst);

        if (length is 0 || length >= text.Length || !char.IsWhiteSpace(text[length]))
        {
            isFirst = false;
            return 0;
        }

        while (length < text.Length && char.IsWhiteSpace(text[length]))
            length++;

        // A heading which is nothing but a number keeps it:
        if (length == text.Length)
        {
            isFirst = false;
            return 0;
        }

        return length;
    }

    /// <summary>
    /// Reads a number of an outline, e.g., "1.", "1.2", "1.2.", or "1)", in the digits of any script.
    /// </summary>
    private static int LengthOfOutlineNumber(string text, out bool isFirst)
    {
        isFirst = false;
        var position = 0;
        var parts = 0;
        var firstValue = 0;
        while (true)
        {
            var start = position;
            while (position < text.Length && char.IsDigit(text[position]))
                position++;

            var digits = position - start;
            if (digits is 0 or > MAX_DIGITS)
                return 0;

            if (parts is 0)
                firstValue = ValueOf(text.AsSpan(start, digits));

            parts++;

            // Another part follows after a period:
            if (position + 1 < text.Length && text[position] is '.' && char.IsDigit(text[position + 1]))
            {
                position++;
                continue;
            }

            break;
        }

        if (position < text.Length && text[position] is '.' or ')')
            position++;
        else if (parts is 1)
            return 0;

        isFirst = firstValue is 1;
        return position;
    }

    /// <summary>
    /// Reads a roman number from 1 to 50 which ends with a period or a parenthesis, e.g., "IV." or "ii)".
    /// </summary>
    private static int LengthOfRomanNumber(string text, out bool isFirst)
    {
        isFirst = false;
        var end = text.IndexOfAny(['.', ')']);
        if (end <= 0)
            return 0;

        var candidate = text[..end];
        var isUpper = candidate.All(char.IsUpper);
        if (!isUpper && !candidate.All(char.IsLower))
            return 0;

        var index = Array.IndexOf(ROMAN_NUMBERS, isUpper ? candidate : candidate.ToUpperInvariant());
        if (index < 0)
            return 0;

        isFirst = index is 0;
        return end + 1;
    }

    /// <summary>
    /// Reads a single letter which ends with a period or a parenthesis, e.g., "A." or "b)".
    /// </summary>
    private static int LengthOfLetter(string text, out bool isFirst)
    {
        isFirst = false;
        if (text.Length < 2 || !char.IsLetter(text[0]) || text[1] is not ('.' or ')'))
            return 0;

        isFirst = text[0] is 'A' or 'a';
        return 2;
    }

    private static int ValueOf(ReadOnlySpan<char> digits)
    {
        var value = 0;
        foreach (var digit in digits)
            value = value * 10 + CharUnicodeInfo.GetDecimalDigitValue(digit);

        return value;
    }

    private static string RomanOf(int number)
    {
        string[] tens = [string.Empty, "X", "XX", "XXX", "XL", "L"];
        string[] ones = [string.Empty, "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"];
        return tens[number / 10] + ones[number % 10];
    }

    /// <summary>
    /// Returns the text of a heading as Markdown marks it, without its formatting.
    /// </summary>
    private static string TextOf(ContainerInline? inlines)
    {
        if (inlines is null)
            return string.Empty;

        var text = new StringBuilder();
        foreach (var inline in inlines)
            switch (inline)
            {
                case LiteralInline literal:
                    text.Append(literal.Content.ToString());
                    break;

                case HtmlEntityInline entity:
                    text.Append(entity.Transcoded.ToString());
                    break;

                case CodeInline code:
                    text.Append(code.Content);
                    break;

                case MathInline:
                    text.Append(FORMULA);
                    break;

                case LineBreakInline:
                    text.Append(' ');
                    break;

                case ContainerInline container:
                    text.Append(TextOf(container));
                    break;
            }

        return text.ToString();
    }
}