using AIStudio.Tools.Security;

namespace AIStudio.AIOperations;

/// <summary>
/// What a call of an AI operation runs with, apart from its request.
/// </summary>
/// <param name="Provider">The provider which the caller chose for this call, usually through AIOperationProviderResolver.</param>
/// <param name="ReportingScope">The action the call belongs to, which reports what the filter removes from content the operation gets by itself; null when the call belongs to none.</param>
public sealed record AIOperationContext(Settings.Provider Provider, PromptInjectionReportingScope? ReportingScope = null);