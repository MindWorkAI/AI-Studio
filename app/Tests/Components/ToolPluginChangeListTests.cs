using AIStudio.Components;
using AIStudio.Tools.PluginSystem.ToolPlugins;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks which changes of a tool plugin the consent dialog only counts instead of naming them.
/// </summary>
[TestFixture]
public sealed class ToolPluginChangeListTests
{
    [TestCase(20, ExpectedResult = 0)]
    [TestCase(21, ExpectedResult = 1)]
    [TestCase(300, ExpectedResult = 280)]
    public int ManyFilesAreCounted(int count) => HiddenCountOf(ToolPluginChangeArea.FILE, count);

    [Test]
    public void OnlyFilesAreCounted() => Assert.That(Enum.GetValues<ToolPluginChangeArea>().Where(area => HiddenCountOf(area, 300) > 0), Is.EqualTo(new[] { ToolPluginChangeArea.FILE }), "A plugin could hide a new permission behind many others.");

    private static int HiddenCountOf(ToolPluginChangeArea area, int count) => ToolPluginChangeList.GetHiddenCount(Enumerable.Range(1, count).Select(number => new ToolPluginChange(area, ToolPluginChangeKind.ADDED, $"part-{number}")).GroupBy(change => change.Area).Single());
}