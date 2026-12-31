using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what is stored for the switch of a service which a tool asks.
/// </summary>
[TestFixture]
public sealed class ToolBackendTests
{
    private const string SWITCH_FIELD = "paperbase.enabled";

    // As with the databases of scientific literature, nothing means on, and a value nobody knows means off:
    private static readonly ToolBackend BACKEND = new("PaperBase", SWITCH_FIELD, "ON", "OFF", value => string.IsNullOrEmpty(value) || value is "ON", (_, _, _) => throw new AssertionException("Nobody asked for a test."));

    [TestCase("ON", "ON", null, TestName = "The position of the default stores nothing")]
    [TestCase("OFF", "ON", "OFF", TestName = "Another position than the default is stored")]
    [TestCase("OFF", "OFF", null, TestName = "The position which the organization suggests stores nothing")]
    [TestCase("ON", "OFF", "ON", TestName = "Another position than the suggested one is stored")]
    [TestCase(null, "ON", null, TestName = "A switch nobody used stores nothing")]
    [TestCase("", "OFF", "ON", TestName = "An empty value which switched the service on so far keeps it on")]
    [TestCase("OFF", "NO", "OFF", TestName = "A misspelled suggestion can be replaced by off")]
    [TestCase("ON", "NO", "ON", TestName = "A misspelled suggestion can be replaced by on")]
    public void OnlyWhatDiffersFromTheDefaultIsStored(string? value, string defaultValue, string? expectedValue)
    {
        var settingsValues = value is null ? new() : new Dictionary<string, string> { [SWITCH_FIELD] = value };
        Assert.That(BACKEND.FindValueToStore(settingsValues, defaultValue), Is.EqualTo(expectedValue));
    }
}