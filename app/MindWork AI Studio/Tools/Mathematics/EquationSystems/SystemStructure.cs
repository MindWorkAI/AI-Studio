using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Tells from which unknowns occur in which equations whether there is an equation for each of them.
/// </summary>
public static class SystemStructure
{
    /// <summary>
    /// The degree from which on the roots of a polynomial are not written out.
    /// </summary>
    private const int DEGREE_WITHOUT_FORMULA = 3;

    /// <summary>
    /// Finds an unknown which may have any value, since the equations are too few for all of them.
    /// </summary>
    /// <remarks>
    /// Counting equations is not enough: of g(y, z) = 0, h(y, z) = 0, and k(w, x) = 0, the first two take care of y and z. So each equation
    /// is given to one of its unknowns, as many as possible, and an unknown is free when the others get no fewer equations without it.
    /// </remarks>
    /// <param name="equations">The polynomials.</param>
    /// <param name="unknowns">The positions of the unknowns in the ring. Each of them occurs in an equation.</param>
    /// <param name="isInFunction">Whether an unknown also occurs in a function, whose value will determine it.</param>
    /// <returns>Such an unknown if there is one, or that without which the equations are the easiest, and the last one of these. Null when there is an equation for each.</returns>
    public static int? FindFreeUnknown(IReadOnlyList<ExactPolynomial> equations, IReadOnlyList<int> unknowns, Func<int, bool> isInFunction)
    {
        var count = CountUnknownsWithEquation(equations, unknowns);
        return count == unknowns.Count ? null : unknowns
            .Where(unknown => CountUnknownsWithEquation(equations, [..unknowns.Where(other => other != unknown)]) == count)
            .OrderByDescending(isInFunction)
            .ThenBy(unknown => LowestDegree(equations, unknowns.Where(other => other != unknown)))
            .ThenByDescending(unknown => unknown)
            .First();
    }

    /// <summary>
    /// The lowest degree which an equation has in one of the unknowns, as far as it matters for writing out the solutions.
    /// </summary>
    private static int LowestDegree(IReadOnlyList<ExactPolynomial> equations, IEnumerable<int> unknowns) => unknowns
        .SelectMany(unknown => equations.Where(equation => equation.Unknowns.Contains(unknown)).Select(equation => equation.CoefficientsOf(unknown).Count - 1))
        .Append(DEGREE_WITHOUT_FORMULA)
        .Min();

    /// <summary>
    /// How many unknowns can have an equation of their own at the same time.
    /// </summary>
    private static int CountUnknownsWithEquation(IReadOnlyList<ExactPolynomial> equations, IReadOnlyList<int> unknowns)
    {
        var owners = new Dictionary<int, int>();
        return unknowns.Count(unknown => FindEquationFor(unknown, []));

        // An equation which another unknown has already is taken when that one finds another:
        bool FindEquationFor(int unknown, HashSet<int> visited)
        {
            for (var index = 0; index < equations.Count; index++)
            {
                if (!equations[index].Unknowns.Contains(unknown) || !visited.Add(index))
                    continue;

                if (owners.TryGetValue(index, out var owner) && !FindEquationFor(owner, visited))
                    continue;

                owners[index] = unknown;
                return true;
            }

            return false;
        }
    }
}