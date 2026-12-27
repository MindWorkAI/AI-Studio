using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

namespace AIStudio.Tests.Tools.Mathematics;

[TestFixture]
public sealed class OperationArgumentsTests
{
    private static readonly OperationArguments LIMIT = new("limit");

    [Test]
    public void RefusesWhatWasGivenWithoutBeingUsed()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => LIMIT.RefuseUnused("order", 2, false), Throws.ArgumentException.With.Message.EqualTo("Argument 'order' is not used by the operation 'limit'. Leave it out."));
            Assert.That(() => LIMIT.RefuseUnused("order", string.Empty, false), Throws.ArgumentException, "An empty text was given as well.");
            Assert.That(() => LIMIT.RefuseUnused("order", null, false), Throws.Nothing);
            Assert.That(() => LIMIT.RefuseUnused("order", 2, true), Throws.Nothing);
        }
    }

    [Test]
    public void AsksForWhatIsMissing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => LIMIT.Require("approach", null, true, "it names the point"), Throws.ArgumentException.With.Message.EqualTo("Argument 'approach' is required for the operation 'limit': it names the point."));
            Assert.That(() => LIMIT.Require("approach", null, false, "it names the point"), Throws.Nothing);
            Assert.That(() => LIMIT.Require("approach", "0", true, "it names the point"), Throws.Nothing);
        }
    }
}