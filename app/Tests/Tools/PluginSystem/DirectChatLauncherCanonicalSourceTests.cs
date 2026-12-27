using AIStudio.Tools.PluginSystem.Assistants;

namespace AIStudio.Tests.Tools.PluginSystem;

/// <summary>
/// Checks which launchers AI Studio may write anew without losing a part of their plugin.lua.
/// </summary>
[TestFixture]
public sealed class DirectChatLauncherCanonicalSourceTests
{
    [TestCase("NAME = \"Launcher\"")]
    [TestCase("DESCRIPTION = \"Lists what a project requires (in short).\"")]
    [TestCase("MY_ICON_SVGS = \"\"")]
    public void ALauncherWithoutExtrasMayBeWrittenAnew(string lua) => Assert.That(DirectChatLauncherLuaWriter.IsCanonicalSource(lua), Is.True);

    [TestCase("")]
    [TestCase("  \n")]
    [TestCase("NAME = \"Launcher\"\nICON_SVG = [[<svg/>]]")]
    [TestCase("require(\"icon\")")]
    [TestCase("local icon = require (\"icon\")")]
    public void ALauncherWhichWouldLoseSomethingStaysAsItIs(string lua) => Assert.That(DirectChatLauncherLuaWriter.IsCanonicalSource(lua), Is.False);
}