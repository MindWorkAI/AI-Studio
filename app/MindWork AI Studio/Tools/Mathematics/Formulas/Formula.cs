using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// A formula of the formula book, with everything somebody needs to understand and to use it.
/// </summary>
/// <remarks>
/// It holds texts only: the formula itself stands here once, and both its LaTeX and every computation come from this
/// one spelling, see FormulaExpression. So what the model shows and what a tool computes cannot drift apart.<br/><br/>
/// The texts are written for the model, in our own words and in US English. See "Formula Book" in
/// documentation/Tools.md for how to add a formula.
/// </remarks>
public sealed record Formula
{
    /// <summary>
    /// The ID by which a model asks for exactly this formula, e.g., net_present_value.
    /// </summary>
    /// <remarks>
    /// Lowercase words joined by underscores, at least two of them: a single word such as "annuity" may stand in any
    /// question, so a search could not tell whether it names the formula, see WordSearchIndex.
    /// </remarks>
    public required string Id { get; init; }

    public required FormulaArea Area { get; init; }

    /// <summary>
    /// The usual name in English.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// What the formula gives, and what is often mistaken, such as when the first payment is due.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// Other names and abbreviations by which somebody may look for the formula, in English and German.
    /// </summary>
    /// <remarks>
    /// A search knows a formula by its name and by these words alone, see FormulaSearch.
    /// </remarks>
    public required IReadOnlyList<string> SearchWords { get; init; }

    /// <summary>
    /// The left side in the plain syntax of the Mathematics tools: the variable the formula gives, or one side of an
    /// equation which cannot be solved for it.
    /// </summary>
    public required string Left { get; init; }

    /// <summary>
    /// The right side in the plain syntax of the Mathematics tools.
    /// </summary>
    public required string Right { get; init; }

    /// <summary>
    /// The variable the formula is for.
    /// </summary>
    public required FormulaVariable SolvesFor { get; init; }

    /// <summary>
    /// The other variables, in the order in which to explain them. The index of a sum is none of them.
    /// </summary>
    public required IReadOnlyList<FormulaVariable> Variables { get; init; }

    /// <summary>
    /// When the formula holds.
    /// </summary>
    public IReadOnlyList<FormulaCondition> Conditions { get; init; } = [];

    /// <summary>
    /// The IDs of the tools which compute with the formula, the best one first. Calculate takes nothing but the right side.
    /// </summary>
    /// <remarks>
    /// A model reads only the first one which its chat offers, see FormulaWriter. A tool of another collection may be
    /// missing there, so the last one belongs to the Mathematics collection, like the formula book itself.
    /// </remarks>
    public IReadOnlyList<string> ComputedBy { get; init; } = [ToolSelectionRules.CALCULATE_TOOL_ID];

    /// <summary>
    /// The IDs of formulas which somebody may confuse with this one, or need next.
    /// </summary>
    public IReadOnlyList<string> Related { get; init; } = [];

    /// <summary>
    /// Up to two pages about the formula. Empty for a formula which is common knowledge.
    /// </summary>
    public IReadOnlyList<FormulaSource> Sources { get; init; } = [];

    /// <summary>
    /// All variables, the one the formula is for first.
    /// </summary>
    public IEnumerable<FormulaVariable> AllVariables => [this.SolvesFor, ..this.Variables];

    /// <summary>
    /// Whether the formula gives its variable directly. Otherwise, it is an equation to be solved for it, such as the
    /// one of the internal rate of return.
    /// </summary>
    public bool IsExplicit => this.Left == this.SolvesFor.Symbol;
}