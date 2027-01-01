using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// The tools for computations of business people and economists, which take many steps or a convention.
/// </summary>
/// <remarks>
/// What a single formula answers, such as the payment of a loan, stays with the Mathematics tools: the Formula Book has the
/// formula, and Calculate puts the numbers in. They come along when somebody selects this collection, see
/// ToolSelectionRules.COMPANION_TOOL_IDS. An organization may switch them off, and these tools go on without them, so their
/// texts for the model name no tool of the other collection.<br/><br/>
/// Like the Mathematics tools, these see nothing but what the model writes into their arguments, and nothing leaves AI Studio,
/// so the collection asks for no provider confidence.
/// </remarks>
public sealed class BusinessMathematicsToolCollection : IToolCollection
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(BusinessMathematicsToolCollection).Namespace, nameof(BusinessMathematicsToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(BusinessMathematicsToolCollection).Namespace, nameof(BusinessMathematicsToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.BUSINESS_MATHEMATICS_COLLECTION_ID,
        ToolIds = [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID],
        MinimumProviderConfidence = ConfidenceLevel.NONE,
        DescriptionForLLM = "Judge investments and loans by their cash flows, with or without dates: net present value, every internal rate of return, the interest rate of equal payments, and the annual percentage rate. Everything is computed locally, names its conventions, and is checked.",
    };

    public string Icon => AppIcons.BUSINESS_MATHEMATICS;

    public string GetDisplayName() => TB("Business Mathematics");

    public string GetDescription() => TA("Lets the AI judge investments and loans by their payments instead of estimating, for example, by their net present value or their internal rate of return, right on your computer.");
}