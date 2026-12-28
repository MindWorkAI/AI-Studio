using System.Globalization;
using System.Text.RegularExpressions;

using AIStudio.Chat;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Reads a system of equations, such as x + y = 3 and x - y = 1, and refuses what is none.
/// </summary>
/// <remarks>
/// It takes the equations apart itself and reads each one on its own, so MathExpressionReader keeps refusing a chain such as
/// x = y = 3, which AngouriMath takes for two equations. A refusal also names the equation it means.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static partial class EquationSystemReader
{
    private const int MAX_SHOWN_LENGTH = 120;

    private const string EXAMPLE = "x + y = 3 and x - y = 1";

    /// <summary>
    /// Reads a system of equations.
    /// </summary>
    /// <param name="text">The equations as the model wrote them, joined by 'and'.</param>
    /// <param name="textName">The argument the equations came in, named in every message.</param>
    /// <param name="unknowns">The names of the unknowns.</param>
    /// <param name="unknownsName">The argument the unknowns came in, named in every message.</param>
    /// <returns>The system.</returns>
    /// <exception cref="MathComputationException">The text is no system of equations, too long, or does not go with the unknowns.</exception>
    public static EquationSystem Read(string text, string textName, IReadOnlyList<string> unknowns, string unknownsName)
    {
        if (text.Length > MathLimits.MAX_MATRIX_INPUT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"Argument '{textName}' has {text.Length:N0} characters, but at most {MathLimits.MAX_MATRIX_INPUT_LENGTH:N0} are read for a system of equations."));

        var parts = SplitIntoEquations(text);
        if (parts.Count == 1 && text.Count(character => character == '=') > 1)
            throw new MathComputationException($"Argument '{textName}' has more than one equals sign, but no 'and' outside of parentheses. The equations of a system are joined by 'and', such as {EXAMPLE}.");

        if (Math.Max(parts.Count, unknowns.Count) > MathLimits.MAX_NUMBER_MATRIX_SIZE)
            throw new MathComputationException($"The system has {parts.Count} equations and {unknowns.Count} unknowns, but at most {MathLimits.MAX_NUMBER_MATRIX_SIZE} of each are read.");

        Entity.Equalsf[] equations = [..parts.Select((part, index) => ReadEquation(part, $"{textName}, equation {index + 1}"))];
        Entity.Variable[] variables = [..unknowns.Select(unknown => ReadUnknown(unknown, unknownsName))];
        if (variables.GroupBy(variable => variable.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } repeated)
            throw new MathComputationException($"Argument '{unknownsName}' names '{repeated.Key}' more than once.");

        HashSet<Entity.Variable> used = [..equations.SelectMany(MathVariables.FreeIn)];
        if (variables.FirstOrDefault(variable => !used.Contains(variable)) is { } unused)
            throw new MathComputationException($"Argument '{unknownsName}' names '{unused.Name}', which occurs in no equation of argument '{textName}'.");

        return new(equations, variables);
    }

    private static Entity.Equalsf ReadEquation(string text, string name)
    {
        var statement = MathExpressionReader.Read(text, name);
        if (statement is not Entity.Equalsf { Left: not Entity.Statement, Right: not Entity.Statement } equation)
            throw new MathComputationException($"Argument '{name}' is '{statement.ToString().Shorten(MAX_SHOWN_LENGTH)}', which is no equation. A system holds only equations, joined by 'and', such as {EXAMPLE}.");

        return new(EntryReader.CheckSide(equation.Left, name), EntryReader.CheckSide(equation.Right, name));
    }

    private static Entity.Variable ReadUnknown(string text, string name)
    {
        if (MathExpressionReader.Read(text, name) is not Entity.Variable variable || variable is Entity.Constant)
            throw new MathComputationException($"Argument '{name}' must name the unknowns, such as [\"x\", \"y\"], but has '{text.Shorten(MAX_SHOWN_LENGTH)}'.");

        return variable;
    }

    /// <summary>
    /// Cuts a text at every 'and' which stands outside of all parentheses.
    /// </summary>
    private static List<string> SplitIntoEquations(string text)
    {
        var parts = new List<string>();
        var start = 0;
        foreach (Match match in Conjunction().Matches(text))
            if (!IsInsideParentheses(text.AsSpan(start, match.Index - start)))
            {
                parts.Add(text[start..match.Index].Trim());
                start = match.Index + match.Length;
            }

        parts.Add(text[start..].Trim());
        return parts;
    }

    private static bool IsInsideParentheses(ReadOnlySpan<char> text) => text.Count('(') > text.Count(')');

    // x and y, but neither x_and_y nor band
    [GeneratedRegex(@"(?<![\p{L}\p{N}_])and(?![\p{L}\p{N}_])")]
    private static partial Regex Conjunction();
}