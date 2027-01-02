using AIStudio.Agents.Harnesses;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks whose choice of a provider counts for a role, and in which order.
/// </summary>
[TestFixture]
public sealed class AgentRoleProvidersTests
{
    private static readonly IReadOnlyDictionary<string, string> NOTHING = new Dictionary<string, string>();

    private static readonly IReadOnlyDictionary<string, string> ORGANIZATION = new Dictionary<string, string>
    {
        ["team"] = "organization-team",
        ["team.research"] = "organization-research",
        ["other.research"] = "organization-other",
    };

    private static readonly IReadOnlyDictionary<string, string> USER = new Dictionary<string, string>
    {
        ["team"] = "user-team",
        ["team.research"] = "user-research",
    };

    [Test]
    public void ARoleCountsBeforeItsTeam() => Assert.That(CandidatesOf("research", null, NOTHING, false, USER), Is.EqualTo(new[] { "user-research", "user-team" }));

    [Test]
    public void WhatTheOrganizationFixedLeavesNoOtherChoice()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(CandidatesOf("research", "session", ORGANIZATION, true, USER), Is.EqualTo(new[] { "organization-research", "organization-team" }));
            Assert.That(CandidatesOf("review", "session", ORGANIZATION, true, USER), Is.EqualTo(new[] { "organization-team" }), "An entry for the team stands for all of its roles.");
        }
    }

    [Test]
    public void AFixedTableLeavesTheRolesItDoesNotNameToTheUser()
    {
        var organization = new Dictionary<string, string> { ["team.research"] = "organization-research" };

        Assert.That(CandidatesOf("review", "session", organization, true, USER), Is.EqualTo(new[] { "session", "user-team" }));
    }

    [Test]
    public void APresetComesLast() => Assert.That(CandidatesOf("research", "session", ORGANIZATION, false, USER), Is.EqualTo(new[] { "session", "user-research", "user-team", "organization-research", "organization-team" }));

    [Test]
    public void AnEmptyEntryIsNoChoice() => Assert.That(CandidatesOf("research", " ", NOTHING, false, new Dictionary<string, string> { ["team.research"] = string.Empty }), Is.Empty);

    [TestCase("business_team", true)]
    [TestCase("business_team.research", true)]
    [TestCase("business_team.research.web", false)]
    [TestCase("business_team.", false)]
    [TestCase(".research", false)]
    [TestCase("Business Team", false)]
    [TestCase("", false)]
    public void AKeyNamesATeamOrOneOfItsRoles(string key, bool isValid) => Assert.That(AgentRoleProviders.IsValidKey(key), Is.EqualTo(isValid));

    private static IReadOnlyList<string> CandidatesOf(string roleId, string? sessionProviderId, IReadOnlyDictionary<string, string> organizationTable, bool isLocked, IReadOnlyDictionary<string, string> userTable) =>
        AgentRoleProviders.CandidatesOf(new("team"), new(roleId), sessionProviderId, organizationTable, isLocked, userTable);
}