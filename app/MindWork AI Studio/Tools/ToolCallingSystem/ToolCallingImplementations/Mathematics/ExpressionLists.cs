using System.Text.Json;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Reads lists of expressions, such as coefficients, and lists of such lists, such as vectors or the rows of a matrix.
/// </summary>
/// <remarks>
/// The schema asks for every expression as a string, since a number of JSON cannot hold 1/3 or sqrt(2). Many models write
/// a plain number without quotes all the same. It says the same as the string, so its JSON counts as the expression, which
/// keeps every digit. Every value stays where it stands, also one which is there twice: (1, 1, 0) has three entries.
/// <br/><br/>
/// Whether an expression can be read shows later, see EntryReader.
/// </remarks>
internal static class ExpressionLists
{
    private const string EXPRESSION_EXPECTATION = "a string with a number or a formula, such as \"1/3\"";

    private const string NAMES_EXPECTATION = "a list of variables, such as [\"x\", \"y\"]";

    /// <summary>
    /// Reads a list of lists which the model always has to pass.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="listName">What a refusal calls an inner list, such as vector.</param>
    /// <param name="listExpectation">What an inner list has to be, completing "must be ...".</param>
    /// <returns>The inner lists in the order of the model; there may be none, and each of them may be empty.</returns>
    /// <exception cref="ArgumentException">The argument is missing, no list of lists, or holds anything but texts and numbers.</exception>
    public static IReadOnlyList<IReadOnlyList<string>> ReadRequiredLists(JsonElement arguments, string argument, string listName, string listExpectation) =>
        ReadLists(ToolArgumentReader.ReadRequiredLists(arguments, argument, listExpectation), argument, listName);

    /// <summary>
    /// Reads a list of lists which the model may leave out.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="listName">What a refusal calls an inner list, such as row.</param>
    /// <param name="listExpectation">What an inner list has to be, completing "must be ...".</param>
    /// <param name="whenLeftOut">When to leave it out, completing "Leave it out ...".</param>
    /// <returns>The inner lists in the order of the model, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list of lists, or holds anything but texts and numbers.</exception>
    public static IReadOnlyList<IReadOnlyList<string>>? ReadOptionalLists(JsonElement arguments, string argument, string listName, string listExpectation, string whenLeftOut) =>
        ToolArgumentReader.ReadOptionalLists(arguments, argument, listExpectation, whenLeftOut) is { } lists ? ReadLists(lists, argument, listName) : null;

    /// <summary>
    /// Reads a list which the model may leave out.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="whenLeftOut">When to leave it out, completing "Leave it out ...".</param>
    /// <returns>The expressions in the order of the model, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but texts and numbers.</exception>
    public static IReadOnlyList<string>? ReadOptionalList(JsonElement arguments, string argument, string whenLeftOut) =>
        ToolArgumentReader.ReadOptionalValues(arguments, argument, whenLeftOut) is { } values ? ReadExpressions(values, argument, string.Empty) : null;

    /// <summary>
    /// Reads a list of variables which the model may leave out.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="whenLeftOut">When to leave it out, completing "Leave it out ...".</param>
    /// <returns>The names in the order of the model, or null when it left the argument out.</returns>
    /// <exception cref="ArgumentException">The argument is no list, or holds anything but texts.</exception>
    public static IReadOnlyList<string>? ReadOptionalNames(JsonElement arguments, string argument, string whenLeftOut) =>
        ToolArgumentReader.ReadOptionalValues(arguments, argument, whenLeftOut, NAMES_EXPECTATION) is { } values ? [..values.Select(value => ReadName(value, argument))] : null;

    private static string ReadName(JsonElement value, string argument) => ToolArgumentReader.TryGetText(value, out var text)
        ? text.Trim()
        : throw new ArgumentException($"Argument '{argument}' must be {NAMES_EXPECTATION}, but one of its entries was {ToolArgumentReader.Echo(value)}.");

    private static string[][] ReadLists(IReadOnlyList<JsonElement> lists, string argument, string listName) => [..lists.Select((list, index) => ReadExpressions([..list.EnumerateArray()], argument, $" of {listName} {index + 1}"))];

    private static string[] ReadExpressions(IReadOnlyList<JsonElement> values, string argument, string place) => [..values.Select((value, index) => TryReadExpression(value, out var expression)
        ? expression
        : throw new ArgumentException($"Every entry of argument '{argument}' must be {EXPRESSION_EXPECTATION}, but entry {index + 1}{place} was {ToolArgumentReader.Echo(value)}."))];

    private static bool TryReadExpression(JsonElement value, out string expression)
    {
        if (ToolArgumentReader.TryGetText(value, out var text))
        {
            expression = text.Trim();
            return true;
        }

        expression = value.GetRawText();
        return value.ValueKind is JsonValueKind.Number;
    }
}