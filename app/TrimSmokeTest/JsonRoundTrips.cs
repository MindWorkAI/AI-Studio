using System.Text.Json;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;
using AIStudio.Assistants.VisualBriefing;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;

using Microsoft.AspNetCore.Components.Forms;

namespace AIStudio.TrimSmokeTest;

/// <summary>
/// Writes and reads filled values of the roots which matter most, since some parts of a contract only come
/// into play once there is a value, e.g., the factory which builds an immutable collection.
/// </summary>
/// <remarks>
/// Blazor writes some state of its own as JSON, too: it puts it into the page and reads it again when the
/// circuit starts. When that fails, the circuit closes at once, and the window of AI Studio stays empty.
/// </remarks>
public static class JsonRoundTrips
{
    private const string TEXT_WITH_WEB_ADDRESS = "The details are on https://example.org/chosen.";

    /// <summary>
    /// The options with which Blazor writes and reads its state, as JsonSerializerOptionsProvider in ASP.NET Core sets them.
    /// </summary>
    private static readonly JsonSerializerOptions BLAZOR_STATE_OPTIONS = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
    };

    /// <summary>
    /// Returns a description of every value which does not survive being written and read again.
    /// </summary>
    /// <returns>One line per failure, naming the type which failed.</returns>
    public static IReadOnlyList<string> FindLosses()
    {
        var restrictions = ChatRestrictions.NONE.WithWebAddressesWrittenByModelIn(TEXT_WITH_WEB_ADDRESS);
        var chat = new ChatThread
        {
            Name = "Trim smoke test",
            Blocks =
            [
                new ContentBlock
                {
                    Time = DateTimeOffset.UnixEpoch,
                    ContentType = ContentType.TEXT,
                    Content = new ContentText { Text = TEXT_WITH_WEB_ADDRESS },
                    Role = ChatRole.USER,
                },
                new ContentBlock
                {
                    Time = DateTimeOffset.UnixEpoch,
                    ContentType = ContentType.TEXT,
                    Content = new ContentText { Text = "The paper says so.", Sources = [new("A paper", "https://example.org/paper", SourceOrigin.TOOL) { Reference = new() { Type = BibliographicReferenceType.PREPRINT, Title = "A paper", Authors = ["山中伸弥"], AuthorCount = 1, Year = 2026 } }] },
                    Role = ChatRole.AI,
                },
            ],

            // The name of a kind which only a newer version knows has to survive, too:
            KeptCalculationResults = [new() { Id = "r1", Kind = CalculationResultKind.VECTOR }, new() { Id = "r2", KindName = "HOLOGRAM" }],
        };

        chat.RequireRestrictions(restrictions);

        var failures = new List<string>();
        AddLooserUnknownValue<ChatThread>("""{ "data_security": "FROM_A_NEWER_VERSION" }""", WorkspaceBehaviour.JSON_OPTIONS, value => value.DataSecurity is DataSourceSecurity.SELF_HOSTED, failures);
        AddLooserUnknownValue<Data>(
            """
            {
              "Confidence": { "GlobalMinimumConfidence": "FROM_A_NEWER_VERSION", "CustomConfidenceScheme": { "OPEN_AI": "FROM_A_NEWER_VERSION" } },
              "Mailboxes": [ { "ConfidenceLevel": "FROM_A_NEWER_VERSION" } ]
            }
            """,
            SettingsManager.JSON_OPTIONS,
            value => value.Confidence.GlobalMinimumConfidence is ConfidenceLevel.HIGH
                     && value.Confidence.CustomConfidenceScheme.GetValueOrDefault(LLMProviders.OPEN_AI) is ConfidenceLevel.UNTRUSTED
                     && value.Mailboxes.Single().ConfidenceLevel is ConfidenceLevel.NONE,
            failures);

        AddLooserUnknownValue<AgentSession>(
            """
            {
              "format_version": 1,
              "status": "FROM_A_NEWER_VERSION",
              "restrictions": {
                "provider_confidence": "FROM_A_NEWER_VERSION",
                "data_security": "FROM_A_NEWER_VERSION",
                "outbound_data": { "restriction": "FROM_A_NEWER_VERSION", "origin": "FROM_A_NEWER_VERSION", "reference": "" },
                "web_addresses_written_by_models": []
              }
            }
            """,
            AgentModeJson.OPTIONS,
            value => value.Status is AgentSessionStatus.INTERRUPTED
                     && value.Restrictions.ProviderConfidence is ConfidenceLevel.HIGH
                     && value.Restrictions.DataSecurity is DataSourceSecurity.SELF_HOSTED
                     && value.Restrictions.OutboundData.Restriction is OutboundDataRestriction.ONLY_CONFIGURED_SERVICES,
            failures);

        AddLoss(chat, WorkspaceBehaviour.JSON_OPTIONS, failures);
        AddLoss(new AgentSession { Name = "Trim smoke test", Restrictions = restrictions, HarnessId = new("a_team"), Flow = new() { Stations = [new() { Id = new("research"), Kind = AgentFlowStationKind.ROLES, RoleIds = [new("research")] }], Handovers = [new() { From = new("task"), To = new("research"), Kind = AgentFlowHandoverKind.NEXT, MaximumTimes = 2 }] }, Plan = new() { Goal = "A goal", Steps = [new() { Id = 1, RoleId = new("research"), DependsOn = [1] }] }, ProviderIdByRole = { [new("research")] = "1" } }, AgentModeJson.OPTIONS, failures);
        AddLoss(new AgentMaterial { Title = "Trim smoke test", Restrictions = restrictions, Sources = [new("A page", "https://example.org/page", SourceOrigin.TOOL)], WebAddressesFromTools = ["https://example.org/page"] }, AgentModeJson.OPTIONS, failures);
        AddLoss(new List<AgentMaterialPassage> { new() { Start = 1, End = 2, Passage = new() { Text = "A", SurroundingContent = ["B"] } } }, AgentModeJson.OPTIONS, failures);
        AddLoss(new AgentSessionEvent { Kind = AgentSessionEventKind.RUN_STARTED, RunId = 1 }, AgentModeJson.LINE_OPTIONS, failures);
        AddLoss(new Data(), SettingsManager.JSON_OPTIONS, failures);
        AddLoss(new VisualBriefingManifest { Name = "Trim smoke test", Restrictions = restrictions }, VisualBriefingJson.Persistence, failures);

        //
        // Since .NET 10, Blazor carries the antiforgery token from the page into the circuit:
        //
        AddLoss(new AntiforgeryRequestToken("Trim smoke test", "__RequestVerificationToken"), BLAZOR_STATE_OPTIONS, failures);
        return failures;
    }

    /// <summary>
    /// Reads JSON with values which only a newer version knows. The converters behind them are ones which a published
    /// build has to keep.
    /// </summary>
    private static void AddLooserUnknownValue<T>(string json, JsonSerializerOptions options, Func<T, bool> isStrict, List<string> failures)
    {
        try
        {
            if (JsonSerializer.Deserialize<T>(json, options) is not { } value || !isStrict(value))
                failures.Add($"{typeof(T).Name}: an unknown value counts as another one than the strictest.");
        }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or JsonException)
        {
            failures.Add($"{typeof(T).Name}: {exception.Message}");
        }
    }

    private static void AddLoss<T>(T value, JsonSerializerOptions options, List<string> failures)
    {
        try
        {
            var json = JsonSerializer.Serialize(value, options);
            var jsonAgain = JsonSerializer.Serialize(JsonSerializer.Deserialize<T>(json, options), options);
            if (jsonAgain != json)
                failures.Add($"{typeof(T).Name}: written again after reading, it gives other JSON than before.");
        }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or JsonException)
        {
            failures.Add($"{typeof(T).Name}: {exception.Message}");
        }
    }
}