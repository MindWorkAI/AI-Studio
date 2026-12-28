using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Everything which computes exactly with the entries of one call: the ring, its fractions, and the way there and back.
/// </summary>
/// <remarks>
/// Make one for each call of a tool, since the ring counts the work of the call, and call it inside a computation of
/// MathComputationService.
/// </remarks>
public sealed class ExactArithmetic
{
    /// <summary>
    /// Creates the arithmetic for one call.
    /// </summary>
    /// <param name="domain">Whether the variables stand for real or for complex numbers.</param>
    /// <param name="doubtfulValues">Counts the values which take many digits.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    public ExactArithmetic(Domain domain, DoubtfulValues doubtfulValues, ILogger logger, CancellationToken token)
    {
        this.Ring = new(token);
        this.Fractions = new(this.Ring);
        this.Writer = new(this.Ring);
        this.Cancellation = new(this.Ring, this.Writer);
        this.ZeroTest = new(this.Ring, this.Writer, domain, doubtfulValues, logger);
        this.Reader = new(this.Ring, this.Fractions, this.Writer, this.ZeroTest, doubtfulValues);
    }

    /// <summary>
    /// Computes with polynomials.
    /// </summary>
    public ExactRing Ring { get; }

    /// <summary>
    /// Computes with fractions of polynomials.
    /// </summary>
    public ExactFractions Fractions { get; }

    /// <summary>
    /// Writes values as expressions.
    /// </summary>
    public ExactWriter Writer { get; }

    /// <summary>
    /// Cancels common factors.
    /// </summary>
    public ExactCancellation Cancellation { get; }

    /// <summary>
    /// Decides whether a value is 0.
    /// </summary>
    public ExactZeroTest ZeroTest { get; }

    /// <summary>
    /// Reads expressions.
    /// </summary>
    public ExactReader Reader { get; }

    /// <summary>
    /// Whether everything known about the values so far is certain, and nothing rests on digits.
    /// </summary>
    public bool IsCertain => this.ZeroTest.IsCertain && this.Reader.IsCertain;

    /// <summary>
    /// Whether the value of a polynomial depends on variables.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>True, when there is a variable or a formula with variables among its unknowns.</returns>
    public bool DependsOnVariables(ExactPolynomial value) => value.Unknowns.Any(unknown => this.Ring.Unknowns[unknown].Kind is ExactUnknownKind.VARIABLE or ExactUnknownKind.FUNCTION);
}