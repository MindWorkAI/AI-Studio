using System.Text.Json;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tests.Agents.Sessions;

/// <summary>
/// Checks the files of the agent team word by word.
/// </summary>
/// <remarks>
/// Older versions of AI Studio read what a newer one wrote, and backups hold these files for years. A test which fails
/// here says that the format changed: raise AgentSession.CURRENT_FORMAT_VERSION, and check that the sessions stored so
/// far are still read.
/// </remarks>
[TestFixture]
public sealed class AgentSessionFormatTests
{
    private const string SESSION_JSON = """
        {
          "format_version": 1,
          "name": "Messe in Köln",
          "task": "Vergleiche die Anbieter.\nDanke! 日本",
          "harness_id": "small_team",
          "harness_name": "Kleines Team",
          "flow": {
            "stations": [
              {
                "id": "task",
                "kind": "TASK",
                "name": "Auftrag",
                "role_ids": [],
                "is_required": false
              },
              {
                "id": "research",
                "kind": "ROLES",
                "name": "Recherche",
                "role_ids": [
                  "research"
                ],
                "is_required": false
              },
              {
                "id": "review",
                "kind": "ROLES",
                "name": "Prüfung",
                "role_ids": [
                  "review"
                ],
                "is_required": true
              },
              {
                "id": "result",
                "kind": "RESULT",
                "name": "Ergebnis",
                "role_ids": [],
                "is_required": false
              }
            ],
            "handovers": [
              {
                "from": "task",
                "to": "research",
                "kind": "NEXT",
                "outcome": "DONE",
                "label": ""
              },
              {
                "from": "research",
                "to": "review",
                "kind": "NEXT",
                "outcome": "DONE",
                "label": ""
              },
              {
                "from": "review",
                "to": "research",
                "kind": "NEXT",
                "outcome": "NEEDS_CHANGES",
                "label": "Nachbessern",
                "maximum_times": 2
              },
              {
                "from": "review",
                "to": "result",
                "kind": "NEXT",
                "outcome": "APPROVED",
                "label": "In Ordnung"
              }
            ]
          },
          "status": "WAITING_FOR_APPROVAL",
          "created_at": "2027-01-01T08:00:00+00:00",
          "updated_at": "2027-01-01T09:30:00+00:00",
          "plan": {
            "goal": "Ein Vergleich",
            "steps": [
              {
                "id": 1,
                "title": "Suchen",
                "role_id": "research",
                "instructions": "Suche nach Messebauern.",
                "depends_on": [],
                "is_search_request": true,
                "status": "DONE",
                "status_reason": ""
              },
              {
                "id": 2,
                "title": "Prüfen",
                "role_id": "review",
                "instructions": "Prüfe den Vergleich.",
                "depends_on": [
                  1
                ],
                "is_search_request": false,
                "status": "OPEN",
                "status_reason": ""
              }
            ],
            "approved_at": null
          },
          "provider_id_by_role": {
            "research": "f0f3cf4b-9a5c-4b5f-8e35-b0f3b2a5b0a1"
          },
          "budget": {
            "level": "MEDIUM",
            "maximum_tokens": 6000000,
            "maximum_active_minutes": 180,
            "maximum_sub_agents": 24
          },
          "restrictions": {
            "provider_confidence": "MEDIUM",
            "data_security": "SELF_HOSTED",
            "outbound_data": {
              "restriction": "ONLY_LINKS_FROM_CHAT",
              "origin": "NONE",
              "reference": ""
            },
            "web_addresses_written_by_models": []
          },
          "folders": [
            {
              "path": "/samples",
              "access": "READ"
            }
          ]
        }
        """;

    private static AgentSession CreateSession() => new()
    {
        Name = "Messe in Köln",
        Task = "Vergleiche die Anbieter.\nDanke! 日本",
        HarnessId = new("small_team"),
        HarnessName = "Kleines Team",
        Flow = new()
        {
            Stations =
            [
                new() { Id = new("task"), Kind = AgentFlowStationKind.TASK, Name = "Auftrag" },
                new() { Id = new("research"), Kind = AgentFlowStationKind.ROLES, Name = "Recherche", RoleIds = [new("research")] },
                new() { Id = new("review"), Kind = AgentFlowStationKind.ROLES, Name = "Prüfung", RoleIds = [new("review")], IsRequired = true },
                new() { Id = new("result"), Kind = AgentFlowStationKind.RESULT, Name = "Ergebnis" },
            ],
            Handovers =
            [
                new() { From = new("task"), To = new("research"), Kind = AgentFlowHandoverKind.NEXT },
                new() { From = new("research"), To = new("review"), Kind = AgentFlowHandoverKind.NEXT },
                new() { From = new("review"), To = new("research"), Kind = AgentFlowHandoverKind.NEXT, Outcome = AgentFlowOutcome.NEEDS_CHANGES, Label = "Nachbessern", MaximumTimes = 2 },
                new() { From = new("review"), To = new("result"), Kind = AgentFlowHandoverKind.NEXT, Outcome = AgentFlowOutcome.APPROVED, Label = "In Ordnung" },
            ],
        },
        Status = AgentSessionStatus.WAITING_FOR_APPROVAL,
        CreatedAt = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero),
        UpdatedAt = new(2027, 1, 1, 9, 30, 0, TimeSpan.Zero),
        Plan = new()
        {
            Goal = "Ein Vergleich",
            Steps =
            [
                new() { Id = 1, Title = "Suchen", RoleId = new("research"), Instructions = "Suche nach Messebauern.", IsSearchRequest = true, Status = AgentPlanStepStatus.DONE },
                new() { Id = 2, Title = "Prüfen", RoleId = new("review"), Instructions = "Prüfe den Vergleich.", DependsOn = [1] },
            ],
        },
        ProviderIdByRole = { [new("research")] = "f0f3cf4b-9a5c-4b5f-8e35-b0f3b2a5b0a1" },
        Budget = new() { Level = AgentBudgetLevel.MEDIUM, MaximumTokens = 6_000_000, MaximumActiveMinutes = 180, MaximumSubAgents = 24 },
        Restrictions = new(ConfidenceLevel.MEDIUM, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.NONE, string.Empty), []),
        Folders = [new() { Path = "/samples", Access = ChatFolderAccess.READ }],
    };

    [Test]
    public void ASessionIsWrittenAsEver()
    {
        var json = JsonSerializer.Serialize(CreateSession(), AgentModeJson.OPTIONS);
        Assert.That(json.ReplaceLineEndings("\n"), Is.EqualTo(SESSION_JSON.ReplaceLineEndings("\n")));
    }

    [Test]
    public void AStoredSessionIsReadWithAllItsValues()
    {
        var session = JsonSerializer.Deserialize<AgentSession>(SESSION_JSON, AgentModeJson.OPTIONS)!;
        Assert.That(JsonSerializer.Serialize(session, AgentModeJson.OPTIONS).ReplaceLineEndings("\n"), Is.EqualTo(SESSION_JSON.ReplaceLineEndings("\n")));
    }

    [Test]
    public void AnEventFitsIntoOneLine()
    {
        var json = JsonSerializer.Serialize(new AgentSessionEvent
        {
            Time = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero),
            Kind = AgentSessionEventKind.STEP_CHANGED,
            RunId = 3,
            StepId = 2,
            Detail = "first\r\nsecond\u2028third",
        }, AgentModeJson.LINE_OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json, Does.StartWith("""{"time":"2027-01-01T08:00:00+00:00","kind":"STEP_CHANGED","run_id":3,"step_id":2,"detail":"first\r\nsecond"""));
            Assert.That(json, Does.Not.Contain("\n").And.Not.Contain("\r"));
            Assert.That(JsonSerializer.Deserialize<AgentSessionEvent>(json, AgentModeJson.LINE_OPTIONS)!.Detail, Is.EqualTo("first\r\nsecond\u2028third"));
        }
    }

    [Test]
    public void AnEventOfANewerVersionKeepsItsName()
    {
        var sessionEvent = JsonSerializer.Deserialize<AgentSessionEvent>("""{"time":"2027-01-01T08:00:00+00:00","kind":"FROM_A_NEWER_VERSION","mood":"good"}""", AgentModeJson.LINE_OPTIONS)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sessionEvent.Kind, Is.EqualTo(AgentSessionEventKind.UNKNOWN));
            Assert.That(sessionEvent.KindName, Is.EqualTo("FROM_A_NEWER_VERSION"));
        }
    }

    /// <summary>
    /// Nobody may take content for public only because its file says nothing about it.
    /// </summary>
    [TestCase("""{ "format_version": 1 }""")]
    [TestCase("""{ "format_version": 1, "restrictions": null }""")]
    [TestCase("""{ "format_version": 1, "restrictions": {} }""")]
    [TestCase("""{ "format_version": 1, "restrictions": { "data_security": "ALLOW_ANY", "outbound_data": { "restriction": "UNRESTRICTED", "origin": "NONE", "reference": "" }, "web_addresses_written_by_models": [] } }""")]
    [TestCase("""{ "format_version": 1, "restrictions": { "provider_confidence": "NONE", "data_security": "ALLOW_ANY", "outbound_data": {}, "web_addresses_written_by_models": [] } }""")]
    [TestCase("""{ "restrictions": { "provider_confidence": "NONE", "data_security": "ALLOW_ANY", "outbound_data": { "restriction": "UNRESTRICTED", "origin": "NONE", "reference": "" }, "web_addresses_written_by_models": [] } }""")]
    public void ASessionWithoutItsRestrictionsOrItsVersionIsNotRead(string json)
    {
        Assert.That(() => JsonSerializer.Deserialize<AgentSession>(json, AgentModeJson.OPTIONS), Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void WhatAFileLeavesOutGetsItsDefault()
    {
        const string JSON = """{ "format_version": 1, "restrictions": { "provider_confidence": "NONE", "data_security": "NOT_SPECIFIED", "outbound_data": { "restriction": "UNRESTRICTED", "origin": "NONE", "reference": "" }, "web_addresses_written_by_models": [] } }""";
        var session = JsonSerializer.Deserialize<AgentSession>(JSON, AgentModeJson.OPTIONS)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(JsonSerializer.Serialize(session.Restrictions, AgentModeJson.OPTIONS), Is.EqualTo(JsonSerializer.Serialize(ChatRestrictions.NONE, AgentModeJson.OPTIONS)));
            Assert.That(session.Status, Is.EqualTo(AgentSessionStatus.CREATED));
            Assert.That(session.Plan, Is.Null);
            Assert.That(AgentFlowValidator.Validate(session.Flow, []), Is.Not.Empty, "A session without a flow cannot go on.");
            Assert.That(session.ProviderIdByRole, Is.Empty);
            Assert.That(session.Folders, Is.Empty);
            Assert.That(session.Budget.MaximumTokens, Is.Zero, "A budget which nobody knows allows nothing.");
            Assert.That(session.Name, Is.Empty);
        }
    }
}