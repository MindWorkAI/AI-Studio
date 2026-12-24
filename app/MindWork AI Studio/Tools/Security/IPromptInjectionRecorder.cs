namespace AIStudio.Tools.Security;

/// <summary>
/// Keeps what the filter removed from the content of one action, next to the report the user gets.
/// </summary>
/// <remarks>
/// Handed over with PromptInjectionGuardService.BeginAction. The answer of an AI is one, see
/// ContentText.PromptInjections: it lists what was removed from the content it rests on.
/// </remarks>
public interface IPromptInjectionRecorder
{
    /// <summary>
    /// Notes what was filtered out of one piece of content.
    /// </summary>
    /// <remarks>
    /// Called right when the content was filtered, from any thread, and several calls may overlap.
    /// </remarks>
    /// <param name="result">What was filtered out of the content.</param>
    public void RecordPromptInjections(PromptInjectionScanResult result);
}