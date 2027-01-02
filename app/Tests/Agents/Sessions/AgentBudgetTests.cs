using AIStudio.Agents.Sessions;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Agents.Sessions;

/// <summary>
/// Checks what a team may use at each level, and that the limits of the settings always win.
/// </summary>
[TestFixture]
public sealed class AgentBudgetTests
{
    [Test]
    public void AHigherLevelAllowsMore()
    {
        var budgets = Enum.GetValues<AgentBudgetLevel>().Select(AgentBudget.Of).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(budgets.Select(budget => budget.Level), Is.EqualTo(Enum.GetValues<AgentBudgetLevel>()));
            Assert.That(budgets.Select(budget => budget.MaximumTokens), Is.Ordered.Ascending.And.Unique);
            Assert.That(budgets.Select(budget => budget.MaximumActiveMinutes), Is.Ordered.Ascending.And.Unique);
            Assert.That(budgets.Select(budget => budget.MaximumSubAgents), Is.Ordered.Ascending.And.Unique);
        }
    }

    [Test]
    public void EveryLevelFitsIntoTheDefaultLimits()
    {
        var settings = new DataAgentMode();
        foreach (var level in Enum.GetValues<AgentBudgetLevel>())
        {
            var budget = AgentBudget.Of(level);
            var limited = AgentBudget.Limit(budget, settings);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(limited.MaximumTokens, Is.EqualTo(budget.MaximumTokens), level.ToString());
                Assert.That(limited.MaximumActiveMinutes, Is.EqualTo(budget.MaximumActiveMinutes), level.ToString());
                Assert.That(limited.MaximumSubAgents, Is.EqualTo(budget.MaximumSubAgents), level.ToString());
            }
        }
    }

    [Test]
    public void ALowerLimitWinsOverTheLevel()
    {
        var settings = new DataAgentMode { MaximumTokensPerSession = 3_000_000, MaximumActiveMinutesPerSession = 90, MaximumSubAgentsPerSession = 10 };
        var budget = AgentBudget.Limit(AgentBudget.Of(AgentBudgetLevel.LARGE), settings);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(budget.Level, Is.EqualTo(AgentBudgetLevel.LARGE));
            Assert.That(budget.MaximumTokens, Is.EqualTo(3_000_000));
            Assert.That(budget.MaximumActiveMinutes, Is.EqualTo(90));
            Assert.That(budget.MaximumSubAgents, Is.EqualTo(10));
        }
    }
}