using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lists what differs between a tool plugin and the version of it the user consented to.
/// </summary>
public partial class ToolPluginChangeList : MSGComponentBase
{
    /// <summary>
    /// How many files the list names. A plugin may bring hundreds of them, and their names tell little.
    /// </summary>
    private const int MAX_SHOWN_FILES = 20;

    /// <summary>
    /// The differences, see ToolPluginChange.Between.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ToolPluginChange> Changes { get; set; } = [];

    /// <summary>
    /// How many differences of an area the list only counts. Except for files, it names all of them: a new permission must not hide behind others.
    /// </summary>
    internal static int GetHiddenCount(IGrouping<ToolPluginChangeArea, ToolPluginChange> changesOfArea) => changesOfArea.Key is ToolPluginChangeArea.FILE ? Math.Max(0, changesOfArea.Count() - MAX_SHOWN_FILES) : 0;
}