namespace AIStudio.Models;

/// <summary>
/// How much one request may ask of strict mode for tools, where anybody has said so.
/// </summary>
/// <remarks>
/// Whoever enforces strict mode compiles the schemas of all strict tools of a request into one
/// grammar, and a vendor may bound how large that gets. The numbers therefore count over all strict
/// tools of a request together, never per tool, and a tool sent without strict mode does not count.
///
/// Each number stands for itself, because a vendor may state one without the others: null means that
/// nobody stated that one, which is no limit to enforce.
/// </remarks>
/// <param name="MaxTools">How many tools may be strict, or null when nobody has said.</param>
/// <param name="MaxOptionalParameters">How many of their parameters may be left out, or null when nobody has said.</param>
/// <param name="MaxUnionParameters">How many of their parameters may take values of several types, or null when nobody has said.</param>
public readonly record struct StrictToolLimits(int? MaxTools, int? MaxOptionalParameters, int? MaxUnionParameters)
{
    /// <summary>
    /// The limits of a model nobody has written anything about.
    /// </summary>
    public static readonly StrictToolLimits UNKNOWN = new(null, null, null);

    /// <summary>
    /// Whether any of the three numbers is known.
    /// </summary>
    public bool IsKnown => this.MaxTools.HasValue || this.MaxOptionalParameters.HasValue || this.MaxUnionParameters.HasValue;
}