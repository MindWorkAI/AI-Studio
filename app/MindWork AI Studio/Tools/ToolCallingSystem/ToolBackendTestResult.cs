namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the test of a service showed, see ToolBackend.TestAsync.
/// </summary>
/// <remarks>
/// A service may want no requests right now. That says nothing about whether it can be reached from here, so such a test is
/// postponed and replaces no earlier result, see DataTools.ScholarlyBackendTests.
/// </remarks>
public sealed record ToolBackendTestResult
{
    private ToolBackendTestResult()
    {
    }

    /// <summary>
    /// What each part of the service showed. Empty when the test was postponed.
    /// </summary>
    public IReadOnlyList<ToolBackendCheck> Checks { get; private init; } = [];

    /// <summary>
    /// Why the test was postponed, in the language of the app, or empty when it was not.
    /// </summary>
    public string PostponedBecause { get; private init; } = string.Empty;

    /// <summary>
    /// A test which checked every part of the service, whatever it showed.
    /// </summary>
    /// <param name="checks">What each part showed.</param>
    public static ToolBackendTestResult Of(IReadOnlyList<ToolBackendCheck> checks) => new() { Checks = checks };

    /// <summary>
    /// A test which has to wait.
    /// </summary>
    /// <param name="reason">Why, in the language of the app. Never a text of the service.</param>
    public static ToolBackendTestResult Postponed(string reason) => new() { PostponedBecause = reason };
}