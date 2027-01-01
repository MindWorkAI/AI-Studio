using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// An amount as a model names it, which may be paid several times in a row.
/// </summary>
/// <remarks>
/// A loan has hundreds of equal payments. A model which had to write them all out would miscount them.
/// </remarks>
/// <param name="Amount">How much is paid each time: above 0 what somebody receives, and below 0 what they pay.</param>
/// <param name="Count">How often it is paid.</param>
/// <param name="Date">When it is paid for the first time, or null for payments without dates.</param>
internal sealed record PaymentGroup(EDecimal Amount, int Count, DateOnly? Date);