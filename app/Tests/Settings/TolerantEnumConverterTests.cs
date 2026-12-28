using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks how the settings read the values of enumerations.
/// </summary>
[TestFixture]
public sealed class TolerantEnumConverterTests
{
    [TestCase("EVERY_MESSAGE")]
    [TestCase("every_message")]
    [TestCase("EveryMessage")]
    [TestCase("everyMessage")]
    public void ANameCountsInAnyCaseStyle(string name)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read<DataSourceRetrievalMode>(name), Is.EqualTo(DataSourceRetrievalMode.EVERY_MESSAGE));
            Assert.That(ReadKey<DataSourceRetrievalMode>(name), Is.EqualTo(DataSourceRetrievalMode.EVERY_MESSAGE));
        }
    }

    /// <summary>
    /// Enum.TryParse reads all of these, some of them as a value which no member has.
    /// </summary>
    [TestCase("1")]
    [TestCase("4711")]
    [TestCase("-1")]
    [TestCase("SEMANTIC_SEARCH, EVERY_MESSAGE")]
    public void ANumberOrSeveralNamesDoNotCount(string text)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read<DataSourceRetrievalMode>(text), Is.EqualTo(default(DataSourceRetrievalMode)));
            Assert.That(ReadKey<DataSourceRetrievalMode>(text), Is.EqualTo(default(DataSourceRetrievalMode)));
        }
    }

    [TestCase("4711")]
    [TestCase("HIGH, LOW")]
    public void NoTextMakesAConfidenceLevelAboveTheHighest(string text) => Assert.That(Enum.IsDefined(Read<ConfidenceLevel>(text)), Is.True, "Such a level would rank above every provider, or let a provider reach every minimum.");

    private static TEnum Read<TEnum>(string text) where TEnum : struct, Enum => JsonSerializer.Deserialize<TEnum>(JsonSerializer.Serialize(text, SettingsManager.JSON_OPTIONS), SettingsManager.JSON_OPTIONS);

    private static TEnum ReadKey<TEnum>(string text) where TEnum : struct, Enum
    {
        var reader = new Utf8JsonReader(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { [text] = string.Empty }, SettingsManager.JSON_OPTIONS));
        reader.Read();
        reader.Read();
        return (TEnum)new TolerantEnumConverter().ReadAsPropertyName(ref reader, typeof(TEnum), SettingsManager.JSON_OPTIONS);
    }
}