using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Takes polynomials of one unknown apart into factors without a common root, so that each root is counted as often as it occurs.
/// </summary>
/// <remarks>
/// AngouriMath takes a polynomial with fractions apart as far as possible, and one with variables in many cases, see ExactCancellation.
/// It says nothing about any other. Such a polynomial stays whole here, unless it has a root several times or shares one with another
/// polynomial.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="unknown">The position of the unknown in the ring.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PolynomialFactors(MatrixWorkspace workspace, int unknown, CancellationToken token)
{
    private readonly UnivariatePolynomials polynomials = new(workspace.Arithmetic, unknown);

    private readonly ModularPolynomials remainders = new(workspace.Arithmetic.Ring, unknown);

    /// <summary>
    /// Finds the factors of a product.
    /// </summary>
    /// <param name="product">The polynomials which are multiplied with each other, none of which is 0. Factors without the unknown are left out.</param>
    /// <returns>The factors with their multiplicities.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS, or nothing decides whether a coefficient is 0.</exception>
    public IReadOnlyList<PolynomialFactor> Of(IEnumerable<ExactPolynomial> product)
    {
        var factors = new List<PolynomialFactor>();
        var open = new Queue<PolynomialFactor>(product.SelectMany(this.KnownFactorsOf));
        while (open.TryDequeue(out var factor))
        {
            token.ThrowIfCancellationRequested();
            if (this.polynomials.DegreeOf(factor.Polynomial) == 0)
                continue;

            if (!factor.IsIrreducible && this.RepeatedPartOf(factor.Polynomial) is { } repeated)
            {
                open.Enqueue(factor with { Polynomial = repeated });
                open.Enqueue(factor with { Polynomial = this.polynomials.QuotientOf(factor.Polynomial, repeated) });
                continue;
            }

            var position = factors.FindIndex(other => this.HaveCommonRoot(factor, other));
            if (position < 0)
            {
                factors.Add(factor);
                continue;
            }

            var other = factors[position];
            if (other.Polynomial.Equals(factor.Polynomial))
            {
                factors[position] = other with { Multiplicity = other.Multiplicity + factor.Multiplicity };
                continue;
            }

            // What both have in common occurs as often as in both of them together:
            var common = this.polynomials.CommonDivisorOf(factor.Polynomial, other.Polynomial);
            factors.RemoveAt(position);
            open.Enqueue(new(common, factor.Multiplicity + other.Multiplicity, false));
            open.Enqueue(factor with { Polynomial = this.polynomials.QuotientOf(factor.Polynomial, common) });
            open.Enqueue(other with { Polynomial = this.polynomials.QuotientOf(other.Polynomial, common) });
        }

        return factors;
    }

    private IEnumerable<PolynomialFactor> KnownFactorsOf(ExactPolynomial polynomial)
    {
        // This is true for nearly every matrix without a special structure, and saves AngouriMath many seconds of searching:
        if (this.polynomials.DegreeOf(polynomial) > 0 && this.remainders.IsCertainlyIrreducible(polynomial))
            return [new(UnivariatePolynomials.PrimitiveOf(polynomial), 1, true)];

        if (polynomial.Digits > MathLimits.MAX_FACTORED_DIGITS)
            return [new(UnivariatePolynomials.PrimitiveOf(polynomial), 1, false)];

        // To AngouriMath, cos(t) and sin(t) are two variables, so what it cannot take apart may still be a square:
        var factorization = workspace.Arithmetic.Cancellation.FactorsOf(polynomial);
        return factorization.Factors.Select(factor => new PolynomialFactor(UnivariatePolynomials.PrimitiveOf(factor.Key), factor.Value, factorization.IsComplete && !factor.Key.HasRoots && workspace.Arithmetic.Ring.AreIndependent(factor.Key.Unknowns)));
    }

    /// <summary>
    /// What a polynomial has in common with its derivative, or null when none of its roots occurs several times.
    /// </summary>
    private ExactPolynomial? RepeatedPartOf(ExactPolynomial polynomial)
    {
        if (this.polynomials.DegreeOf(polynomial) == 1)
            return null;

        var derivative = this.polynomials.DerivativeOf(polynomial);
        if (this.HaveCertainlyNoCommonRoot(polynomial, derivative))
            return null;

        var common = this.polynomials.CommonDivisorOf(polynomial, derivative);
        return this.polynomials.DegreeOf(common) == 0 ? null : common;
    }

    private bool HaveCommonRoot(PolynomialFactor first, PolynomialFactor second)
    {
        if (first.Polynomial.Equals(second.Polynomial))
            return true;

        // Even two factors which cannot be taken apart may share a root, such as x^2 - 2 and x - sqrt(2):
        return !this.HaveCertainlyNoCommonRoot(first.Polynomial, second.Polynomial)
            && this.polynomials.DegreeOf(this.polynomials.CommonDivisorOf(first.Polynomial, second.Polynomial)) > 0;
    }

    /// <summary>
    /// Whether it takes no division to see that two polynomials have no common root.
    /// </summary>
    private bool HaveCertainlyNoCommonRoot(ExactPolynomial first, ExactPolynomial second)
    {
        if (this.remainders.HaveCommonRoot(first, second) is { } haveCommonRoot)
            return !haveCommonRoot;

        // Formulas such as cos(t) depend on each other, so only the values of the coefficients tell:
        var matrix = this.polynomials.SylvesterMatrixOf(first, second);
        return workspace.Determinants.IsOtherThanZero(new([..matrix.Entries.Select(workspace.Arithmetic.Writer.Write)], matrix)) is SymbolicVerification.PROVED or SymbolicVerification.PASSED;
    }
}