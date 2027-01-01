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
        ToolIds = [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID, ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID, ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID],
        MinimumProviderConfidence = ConfidenceLevel.NONE,
        DescriptionForLLM = "Judge investments and loans by their cash flows, with or without dates: net present value, every internal rate of return, the interest rate of equal payments, and the annual percentage rate. Compute the repayment schedule of a loan, and the depreciation schedule of an asset. Everything is computed locally, names its conventions, and is checked.",
    };

    public string Icon => AppIcons.BUSINESS_MATHEMATICS;

    public string GetDisplayName() => TB("Business Mathematics");

    public string GetDescription() => TA("Lets the AI calculate with investments and loans instead of estimating, for example, the net present value, the internal rate of return, or the schedule of a loan or a depreciation, right on your computer.");
}