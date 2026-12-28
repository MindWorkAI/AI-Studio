using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Serialization;

/// <summary>
/// Checks that no value of an enumeration keeps a chat from loading, and that an unknown one never makes a chat
/// more permissive.
/// </summary>
/// <remarks>
/// Whoever adds an enumeration to a chat gets a red test here until ChatEnumConverterFactory says what a value counts
/// as which only a newer version of AI Studio knows.
/// </remarks>
[TestFixture]
public sealed partial class ChatEnumConverterFactoryTests
{
    private const string UNKNOWN_NAME = "\"FROM_A_NEWER_VERSION\"";

    private static readonly string[] UNKNOWN_VALUES =
    [
        UNKNOWN_NAME,
        "\"\"",
        "4711",
        "-1",
        "1.5",
        "99999999999999999999999",
        "null",
        "true",
        """{ "name": "FROM_A_NEWER_VERSION", "details": [ 1, { "level": 2 } ] }""",
        """[ "FROM_A_NEWER_VERSION", [ 1 ] ]""",
    ];

    private static IEnumerable<Type> EnumerationsOfAChat()
    {
        TestHost.PrepareStaticState();
        WorkspaceBehaviour.JSON_OPTIONS.MakeReadOnly(populateMissingResolver: true);
        return JsonTypeGraph.Collect(typeof(ChatThread), WorkspaceBehaviour.JSON_OPTIONS)
            .Select(type => Nullable.GetUnderlyingType(type) ?? type)
            .Where(type => type.IsEnum)
            .Distinct()
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    [TestCaseSource(nameof(EnumerationsOfAChat))]
    public void EveryEnumerationOfAChatHasAValueForUnknownOnes(Type enumeration)
    {
        Assert.That(new ChatEnumConverterFactory().CanConvert(enumeration), Is.True, $"{enumeration.FullName} is part of a chat. Add it to ChatEnumConverterFactory; when it protects data of the user, with its strictest value.");

        var whenUnknown = Read(enumeration, UNKNOWN_NAME);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Enum.IsDefined(enumeration, whenUnknown), Is.True);
            Assert.That(enumeration.IsDefined(typeof(FlagsAttribute), false), Is.False, "A combination of flags has no name of its own, so it would count as unknown.");
            foreach (var value in UNKNOWN_VALUES)
                Assert.That(Read(enumeration, value), Is.EqualTo(whenUnknown), value);
        }
    }

    /// <summary>
    /// The chats which users have on their disks were written this way.
    /// </summary>
    [TestCaseSource(nameof(EnumerationsOfAChat))]
    public void KnownValuesAreWrittenAndReadAsEver(Type enumeration)
    {
        var formerOptions = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) } };
        using (Assert.EnterMultipleScope())
        {
            foreach (var value in Enum.GetValues(enumeration))
            {
                var json = JsonSerializer.Serialize(value, enumeration, WorkspaceBehaviour.JSON_OPTIONS);
                Assert.That(json, Is.EqualTo(JsonSerializer.Serialize(value, enumeration, formerOptions)));
                Assert.That(Read(enumeration, json), Is.EqualTo(value));
                Assert.That(Read(enumeration, json.ToLowerInvariant()), Is.EqualTo(value), "The case never mattered.");
                Assert.That(Read(enumeration, Convert.ToInt32(value).ToString()), Is.EqualTo(value), "A number was read as well.");
            }
        }
    }

    [Test]
    public void AnUnknownValueNeverMakesAChatMorePermissive()
    {
        using (Assert.EnterMultipleScope())
        {
            AssertCountsAsStrictest(ConfidenceLevel.HIGH, ConfidenceLevel.MEDIUM, ConfidenceLevel.MODERATE, ConfidenceLevel.LOW, ConfidenceLevel.VERY_LOW, ConfidenceLevel.UNKNOWN, ConfidenceLevel.UNTRUSTED, ConfidenceLevel.NONE);
            AssertCountsAsStrictest(DataSourceSecurity.SELF_HOSTED, DataSourceSecurity.ALLOW_ANY, DataSourceSecurity.NOT_SPECIFIED);
            AssertCountsAsStrictest(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataRestriction.UNRESTRICTED);
            AssertCountsAsStrictest(ChatFolderAccess.READ, ChatFolderAccess.READ_AND_WRITE);
            AssertCountsAsStrictest(ToolApprovalDecision.NONE, ToolApprovalDecision.DECLINE, ToolApprovalDecision.RUN, ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT);
        }
    }

    /// <summary>
    /// A chat with every enumeration of the fixture unknown at once, which loses nothing but these values.
    /// </summary>
    [Test]
    public void AChatFullOfUnknownValuesIsReadAndKeepsItsRestrictions()
    {
        var chat = ReadChat(JsonGoldenFileTests.ReadFixture("chat.json"));
        chat.Folders = [new() { Path = "/samples", Access = ChatFolderAccess.READ_AND_WRITE }];
        var json = Write(chat);
        var fromNewerVersion = ValueOfAnEnumeration().Replace(json, UNKNOWN_NAME);
        Assert.That(ValueOfAnEnumeration().Count(json), Is.GreaterThan(30), "The fixture does not hold enough values to say anything.");

        var loaded = ReadChat(fromNewerVersion);
        var storedAgain = Write(loaded);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(loaded.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(loaded.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
            Assert.That(loaded.Folders.Single().Access, Is.EqualTo(ChatFolderAccess.READ));
            Assert.That(loaded.Blocks, Has.Count.EqualTo(chat.Blocks.Count));
            Assert.That(WithoutEnumerations(storedAgain), Is.EqualTo(WithoutEnumerations(json)), "Everything else has to stay.");
            Assert.That(Write(ReadChat(storedAgain)), Is.EqualTo(storedAgain), "The chat has to load the next time as well.");
        }
    }

    /// <summary>
    /// The import of a backup reads a chat piece by piece, so an unknown value may be larger than what is there so far.
    /// </summary>
    [Test]
    public async Task AnUnknownValueOfAnySizeIsPassedOverWhileReadingPieceByPiece()
    {
        var details = new string('ä', 100_000);
        var json = $$"""{ "name": "A chat", "required_provider_confidence": { "level": "{{details}}", "more": [ "{{details}}" ] }, "data_security": "ALLOW_ANY" }""";
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        var chat = await JsonSerializer.DeserializeAsync<ChatThread>(stream, WorkspaceBehaviour.JSON_OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat!.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(chat.DataSecurity, Is.EqualTo(DataSourceSecurity.ALLOW_ANY), "What follows has to be read as ever.");
        }
    }

    private static void AssertCountsAsStrictest<TEnum>(TEnum strictest, params TEnum[] otherValues) where TEnum : struct, Enum
    {
        Assert.That(Read(typeof(TEnum), UNKNOWN_NAME), Is.EqualTo(strictest));
        Assert.That(Enum.GetValues<TEnum>(), Is.EquivalentTo(otherValues.Append(strictest)), $"{typeof(TEnum).Name} changed. Versions of AI Studio which are already out there take a new value for {strictest}, so nothing may be added which is stricter than that. When the new value is less strict, add it here.");
    }

    private static object Read(Type enumeration, string json) => JsonSerializer.Deserialize(json, enumeration, WorkspaceBehaviour.JSON_OPTIONS)!;

    private static ChatThread ReadChat(string json) => JsonSerializer.Deserialize<ChatThread>(json, WorkspaceBehaviour.JSON_OPTIONS)!;

    private static string Write(ChatThread chat) => JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS);

    private static string WithoutEnumerations(string json) => FlagOfAnAttachment().Replace(ValueOfAnEnumeration().Replace(json, "\"\""), "\"\"");

    /// <summary>
    /// Only the names of enumerations are written in capitals throughout, e.g., "READ_AND_WRITE", and the types of data
    /// sources, which are no enumeration.
    /// </summary>
    [GeneratedRegex("(?<=\": )(?<!\"\\$\\w+\": )\"[A-Z][A-Z0-9_]+\"")]
    private static partial Regex ValueOfAnEnumeration();

    /// <summary>
    /// These flags follow from the type of an attachment.
    /// </summary>
    [GeneratedRegex("(?<=\"is_(forbidden|valid|image)\": )(true|false)")]
    private static partial Regex FlagOfAnAttachment();
}