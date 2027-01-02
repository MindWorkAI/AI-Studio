using System.Text;
using System.Text.Json;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Sessions;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks that the IDs of agent teams, roles, and stations count as the plain texts they are in files.
/// </summary>
[TestFixture(TypeArgs = [typeof(AgentHarnessId)])]
[TestFixture(TypeArgs = [typeof(AgentRoleId)])]
[TestFixture(TypeArgs = [typeof(AgentStationId)])]
public sealed class AgentTextIdTests<TId> where TId : struct, IAgentTextId<TId>
{
    [Test]
    public void OnlyTheTextCounts()
    {
        var id = TId.Of("review");
        var sameId = TId.Of(new StringBuilder("review").ToString());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(id, Is.EqualTo(sameId));
            Assert.That(id, Is.Not.EqualTo(TId.Of("Review")));
            Assert.That(id.ToString(), Is.EqualTo("review"), "Prompts and the log insert the ID itself.");
        }
    }

    [Test]
    public void AnIdWhichNobodySetIsEmpty()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(default(TId).Value, Is.Empty);
            Assert.That(default(TId), Is.EqualTo(TId.Of(string.Empty)));
        }
    }

    /// <summary>
    /// A plugin may bring any text, and only the check of its team says what is wrong with it.
    /// </summary>
    [TestCase("research")]
    [TestCase("")]
    [TestCase("Not valid, 日本 \"ä\"")]
    public void EveryTextIsStoredAsItIs(string text)
    {
        var id = TId.Of(text);
        var json = JsonSerializer.Serialize(id, AgentModeJson.OPTIONS);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(JsonSerializer.Deserialize<string>(json, AgentModeJson.OPTIONS), Is.EqualTo(text));
            Assert.That(JsonSerializer.Deserialize<TId>(json, AgentModeJson.OPTIONS), Is.EqualTo(id));
        }
    }

    [TestCase("null")]
    [TestCase("1")]
    [TestCase("""{"value":"research"}""")]
    public void NothingButATextIsRead(string json) => Assert.That(IsRead(json), Is.False);

    /// <remarks>
    /// A method of its own, because Rider lists a lambda of a generic fixture as a test which never ran.
    /// </remarks>
    private static bool IsRead(string json)
    {
        try
        {
            JsonSerializer.Deserialize<TId>(json, AgentModeJson.OPTIONS);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}