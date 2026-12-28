using AIStudio.Chat;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Decides whether a polynomial has the value 0, which the rank of a matrix and every division depend on.
/// </summary>
/// <remarks>
/// Integers, roots, i, and variables need no more than a look at the terms, and the same holds next to pi or e. Other unknowns
/// may be related, such as sin(1)^2 + cos(1)^2 - 1. Without variables, many digits decide about them. With variables, a point at
/// which the value is not 0 shows that it is not 0 everywhere; otherwise IdentityProver has to agree that it is.<br/><br/>
/// It never simplifies: AngouriMath takes a tiny number for 0 while it does, and a rank would come out too small.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="ring">The ring the polynomials belong to.</param>
/// <param name="writer">Writes the polynomials as expressions.</param>
/// <param name="domain">Whether the variables stand for real or for complex numbers.</param>
/// <param name="doubtfulValues">Counts the values which take many digits.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
public sealed class ExactZeroTest(ExactRing ring, ExactWriter writer, Domain domain, DoubtfulValues doubtfulValues, ILogger logger)
{
    private const int MAX_SHOWN_LENGTH = 120;

    private readonly IdentityProver prover = new(domain, false, logger);

    private readonly Dictionary<ExactPolynomial, bool> known = [];

    /// <summary>
    /// Whether every answer so far is certain. An answer which rests on digits is not, however many they are.
    /// </summary>
    public bool IsCertain { get; private set; } = true;

    /// <summary>
    /// Whether a polynomial is 0: as a number, or for all values of its variables.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>True, when it is 0.</returns>
    /// <exception cref="MathComputationException">Nothing decides about a formula with variables, or too many values take many digits.</exception>
    public bool IsZero(ExactPolynomial value)
    {
        if (value.IsZero)
            return true;

        if (this.IsCertainlyNotZero(value))
            return false;

        // Multiples of a value which came up before need no second look:
        var primitive = value.WithoutFactor(value.LeadingCoefficient.Sign < 0 ? -value.Content : value.Content, ExactMonomial.ONE);
        if (this.known.TryGetValue(primitive, out var isZero))
            return isZero;

        return this.known[primitive] = this.Decide(primitive);
    }

    /// <summary>
    /// Whether the terms alone tell that a polynomial is not 0.
    /// </summary>
    /// <remarks>
    /// Neither pi nor e is a root of a polynomial with integers and their roots as coefficients. Nobody knows whether the same holds
    /// for the two together.
    /// </remarks>
    private bool IsCertainlyNotZero(ExactPolynomial value)
    {
        var kinds = value.Unknowns.Select(unknown => ring.Unknowns[unknown].Kind).ToList();
        return kinds.All(kind => kind is ExactUnknownKind.VARIABLE or ExactUnknownKind.TRANSCENDENTAL_NUMBER) && kinds.Count(kind => kind is ExactUnknownKind.TRANSCENDENTAL_NUMBER) <= 1;
    }

    private bool Decide(ExactPolynomial value)
    {
        if (value.Unknowns.Any(unknown => ring.Unknowns[unknown].Kind is ExactUnknownKind.FUNCTION))
            return this.DecideFormula(value);

        // It is 0 for all values of the variables exactly when the number in front of each of their products is 0:
        var coefficients = value.Terms
            .GroupBy(term => term.Key.Monomial.Only(this.IsVariable))
            .Select(group => new ExactPolynomial(group.ToDictionary(term => term.Key with { Monomial = term.Key.Monomial.Only(unknown => !this.IsVariable(unknown)) }, term => term.Value)))
            .ToList();
        if (coefficients.Any(this.IsCertainlyNotZero))
            return false;

        this.IsCertain = false;
        return coefficients.All(coefficient => NumericEvaluator.IsZero(writer.Write(coefficient), doubtfulValues));
    }

    private bool IsVariable(int unknown) => ring.Unknowns[unknown].Kind is ExactUnknownKind.VARIABLE;

    private bool DecideFormula(ExactPolynomial value)
    {
        var expression = writer.Write(value);
        if (NumericCheck.AreEqual(expression, Entity.Number.Integer.Zero) is NumericCheckOutcome.FAILED)
        {
            this.IsCertain = false;
            return false;
        }

        // The points of the numeric check are positive, where sqrt(t^2) - t is 0. Those of the prover have both signs:
        var proof = this.prover.Prove(expression, Entity.Number.Integer.Zero);
        if (proof.Verdict is IdentityVerdict.PROVED)
            return true;

        this.IsCertain = false;
        if (proof.Counterexample is not null)
            return false;

        if (proof.IsNumericallyEqual)
            return true;

        throw new MathComputationException($"The tool cannot decide whether '{expression.ToString().Shorten(MAX_SHOWN_LENGTH)}' is 0 for all values of its variables, which the result depends on.");
    }
}