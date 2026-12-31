using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// The tools which compute locally, Calculate, Compute Symbolically, and Linear Algebra, and the Formula Book.
/// </summary>
/// <remarks>
/// All of them use the same syntax and share one computing slot, see MathComputationService, and a model
/// which works with formulas needs them together: symbolic answers are checked with numbers, numbers
/// come from formulas, and the formulas from the Formula Book. They see nothing but what the model writes into
/// their arguments and what they stored in the same chat, and nothing leaves AI Studio, so the collection asks for
/// no provider confidence. More tools of this kind, such as approximations, belong here; a tool which reads local
/// data does not, since it needs a confidence of its own. Read Result does not belong here either: nobody selects
/// it, and once a chat holds a stored result, it offers itself without this collection as well.
/// </remarks>
public sealed class MathematicsToolCollection : IToolCollection
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MathematicsToolCollection).Namespace, nameof(MathematicsToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MathematicsToolCollection).Namespace, nameof(MathematicsToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.MATHEMATICS_COLLECTION_ID,
        ToolIds = [ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID],
        MinimumProviderConfidence = ConfidenceLevel.NONE,
        DescriptionForLLM = "Calculate exactly or to a stated number of digits, work with formulas: simplify, factor, differentiate, integrate, take limits, solve equations and systems of equations, linear or not, and prove or refute that two formulas are equal, and compute with vectors and matrices, including determinants, inverses, eigenvalues, singular values, systems of linear equations, and least squares fits. Look up formulas with their variables, conditions, and sources. Everything is computed locally, and each result is checked where possible.",
    };

    public string Icon => AppIcons.MATHEMATICS;

    public string GetDisplayName() => TB("Mathematics");

    public string GetDescription() => TA("Lets the AI calculate exactly, look formulas up instead of stating them from memory, and work with formulas, vectors, and matrices, such as solving equations, checking an integral, finding the angle between two vectors or the inverse of a matrix, or fitting a line to measured values, right on your computer.");
}