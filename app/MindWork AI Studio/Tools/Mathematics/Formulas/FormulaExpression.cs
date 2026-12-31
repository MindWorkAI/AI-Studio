using AngouriMath;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// A formula of the formula book as an expression, to compute with it, to prove something about it, or to write it.
/// </summary>
/// <remarks>
/// A sum over a list, such as the one of the net present value, is written out term by term before it is computed: the
/// library computes sums in closed form only, and CF_t is a single name for it. The same sum gives the LaTeX.<br/><br/>
/// Use it inside a computation of MathComputationService.
/// </remarks>
public sealed class FormulaExpression
{
    private readonly Formula formula;

    private FormulaExpression(Formula formula, Entity left, Entity right)
    {
        this.formula = formula;
        this.Left = left;
        this.Right = right;
    }

    public Entity Left { get; }

    /// <summary>
    /// The right side. Of a formula which gives its variable directly, this is what to compute.
    /// </summary>
    public Entity Right { get; }

    /// <summary>
    /// Reads a formula.
    /// </summary>
    /// <param name="formula">The formula.</param>
    /// <returns>Its expression, with all its variables.</returns>
    public static FormulaExpression Read(Formula formula) => new(formula, MathExpressionReader.Read(formula.Left, formula.Id), MathExpressionReader.Read(formula.Right, formula.Id));

    /// <summary>
    /// Replaces variables by their values, all at once, so a value may itself contain a variable of the formula.
    /// </summary>
    /// <param name="values">The values. Variables without one stay as they are.</param>
    /// <returns>The formula with the values, its sums over lists written out.</returns>
    public FormulaExpression With(FormulaValues values)
    {
        var foreignVariable = values.SingleValues.Keys.Concat(values.Lists.Keys).FirstOrDefault(variable => !this.formula.AllVariables.Contains(variable));
        if (foreignVariable is not null)
            throw new ArgumentException($"The formula {this.formula.Id} has no variable {foreignVariable.Symbol} with this meaning.", nameof(values));

        var replacements = values.SingleValues.ToDictionary(pair => pair.Key.Symbol, pair => pair.Value, StringComparer.Ordinal);
        var writtenOut = this.WriteOut(LastPosition, replacements);
        return writtenOut.Replace(replacements);

        int? LastPosition(int first, IReadOnlyList<FormulaVariable> variables)
        {
            var lists = variables.Where(values.Lists.ContainsKey).Select(variable => new { Variable = variable, Values = values.Lists[variable] }).ToList();
            if (lists.Count is 0)
                return null;

            if (lists.Count != variables.Count || lists.Any(list => list.Values.Count != lists[0].Values.Count))
                throw new ArgumentException($"The formula {this.formula.Id} needs equally many values for {string.Join(" and ", variables.Select(variable => variable.Symbol))}.", nameof(values));

            foreach (var list in lists)
                for (var index = 0; index < list.Values.Count; index++)
                    replacements[list.Variable.SymbolAt(first + index)] = list.Values[index];

            return first + lists[0].Values.Count - 1;
        }
    }

    /// <summary>
    /// Writes the sums over lists out for a small number of terms, to show how it is done.
    /// </summary>
    /// <param name="last">The last value of the index.</param>
    /// <returns>The formula with one variable for each value of a list, such as CF_0, CF_1, and CF_2.</returns>
    public FormulaExpression WriteOut(int last)
    {
        var replacements = new Dictionary<string, Entity>(StringComparer.Ordinal);
        return this.WriteOut((_, _) => last, replacements).Replace(replacements);
    }

    /// <summary>
    /// The formula as LaTeX.
    /// </summary>
    /// <returns>The LaTeX of the whole equation, without delimiters.</returns>
    public string ToLatex() => MathFormatting.ToLatex(new Entity.Equalsf(this.Left, this.Right), "The formula");

    /// <summary>
    /// What a Mathematics tool computes with, in the plain syntax of these tools.
    /// </summary>
    /// <returns>The right side of a formula which gives its variable directly, otherwise the whole equation.</returns>
    public string ToText() => MathFormatting.ToText(this.formula.IsExplicit ? this.Right : new Entity.Equalsf(this.Left, this.Right), "The formula");

    private FormulaExpression Replace(Dictionary<string, Entity> replacements) => new(this.formula, ReplaceIn(this.Left, replacements), ReplaceIn(this.Right, replacements));

    /// <summary>
    /// Replaces variables in a single pass, so nothing is replaced within a value.
    /// </summary>
    private static Entity ReplaceIn(Entity expression, Dictionary<string, Entity> replacements) => expression.Replace(node => node is Entity.Variable variable && replacements.TryGetValue(variable.Name, out var value) ? value : node);

    /// <summary>
    /// Writes out each sum which runs over a list.
    /// </summary>
    /// <param name="lastPosition">Says for the first index of a sum and the lists it runs over what the last index is, or null when the sum stays as it is.</param>
    /// <param name="replacements">Gets the value of the variable which stands for the last index, such as n.</param>
    private FormulaExpression WriteOut(Func<int, IReadOnlyList<FormulaVariable>, int?> lastPosition, Dictionary<string, Entity> replacements)
    {
        return new(this.formula, this.Left.Replace(WriteOutSum), this.Right.Replace(WriteOutSum));

        Entity WriteOutSum(Entity node)
        {
            if (node is not Entity.Summationf(var term, Entity.Variable index, var from, var to))
                return node;

            var variables = this.formula.AllVariables.Where(variable => variable.Index == index.Name && MathVariables.FreeIn(term).Any(free => free.Name == variable.Symbol)).ToList();
            if (variables.Count is 0)
                return node;

            if (from is not Entity.Number.Integer firstPosition || to is not Entity.Variable lastVariable)
                throw new InvalidOperationException($"A sum over a list has to run from a number to a variable, but the one of the formula {this.formula.Id} runs from {from} to {to}.");

            var first = firstPosition.EInteger.ToInt32Checked();
            if (lastPosition(first, variables) is not { } last)
                return node;

            Entity lastValue = last;
            if (replacements.TryGetValue(lastVariable.Name, out var otherValue) && otherValue != lastValue)
                throw new ArgumentException($"The formula {this.formula.Id} has {last} for {lastVariable.Name}, as its list of values says, not {otherValue}.");

            replacements[lastVariable.Name] = lastValue;
            return Enumerable.Range(first, last - first + 1).Select(position => TermAt(term, index, variables, position)).Aggregate((sum, next) => new Entity.Sumf(sum, next));
        }
    }

    private static Entity TermAt(Entity term, Entity.Variable index, IReadOnlyList<FormulaVariable> variables, int position)
    {
        var replacements = variables.ToDictionary(variable => variable.Symbol, Entity (variable) => MathS.Var(variable.SymbolAt(position)), StringComparer.Ordinal);
        replacements[index.Name] = position;
        return ReplaceIn(term, replacements);
    }
}