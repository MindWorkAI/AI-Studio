using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Reads the values of the tables of a tool plugin, each only when it has the expected type.
/// </summary>
/// <remarks>
/// Lua turns numbers and texts into each other wherever it can. The tables of a tool plugin are a
/// contract, though: a number where a text belongs is a mistake of its author, which the host reports
/// instead of reading the value as something else.
/// </remarks>
internal static class ToolPluginLuaValues
{
    /// <summary>
    /// Reads a text.
    /// </summary>
    public static bool TryReadText(LuaValue value, out string text)
    {
        text = string.Empty;
        if (value.Type is not LuaValueType.String || !value.TryRead<string>(out var read))
            return false;

        text = read;
        return true;
    }

    /// <summary>
    /// Reads a finite number.
    /// </summary>
    public static bool TryReadNumber(LuaValue value, out double number)
    {
        number = 0;
        if (value.Type is not LuaValueType.Number || !value.TryRead<double>(out var read) || !double.IsFinite(read))
            return false;

        number = read;
        return true;
    }

    /// <summary>
    /// Reads true or false.
    /// </summary>
    public static bool TryReadBoolean(LuaValue value, out bool flag)
    {
        flag = false;
        if (value.Type is not LuaValueType.Boolean || !value.TryRead<bool>(out var read))
            return false;

        flag = read;
        return true;
    }

    /// <summary>
    /// Reads a table.
    /// </summary>
    public static bool TryReadTable(LuaValue value, out LuaTable table)
    {
        table = null!;
        if (value.Type is not LuaValueType.Table || !value.TryRead<LuaTable>(out var read))
            return false;

        table = read;
        return true;
    }

    /// <summary>
    /// All entries of a table, in the order Lua keeps them.
    /// </summary>
    public static List<KeyValuePair<LuaValue, LuaValue>> Entries(LuaTable table)
    {
        var entries = new List<KeyValuePair<LuaValue, LuaValue>>();
        var key = LuaValue.Nil;
        while (table.TryGetNext(key, out var pair))
        {
            key = pair.Key;
            entries.Add(pair);
        }

        return entries;
    }

    /// <summary>
    /// Reads a table as a list, whose keys are the numbers from 1 on without a gap.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="values">The values in the order of their keys.</param>
    /// <returns>False for a table with any other key.</returns>
    public static bool TryReadList(LuaTable table, out List<LuaValue> values)
    {
        values = [];
        var valuesByPosition = new SortedDictionary<int, LuaValue>();
        foreach (var (key, value) in Entries(table))
        {
            if (!TryReadNumber(key, out var position) || position < 1 || position > int.MaxValue || Math.Floor(position) != position)
                return false;

            valuesByPosition[(int)position] = value;
        }

        if (valuesByPosition.Count > 0 && valuesByPosition.Keys.Last() != valuesByPosition.Count)
            return false;

        values = valuesByPosition.Values.ToList();
        return true;
    }

    /// <summary>
    /// Reads a list of texts.
    /// </summary>
    /// <param name="value">The value, which has to be a table.</param>
    /// <param name="texts">The texts, in the order of the list.</param>
    /// <returns>False for anything but a list whose entries are all texts.</returns>
    public static bool TryReadTextList(LuaValue value, out List<string> texts)
    {
        texts = [];
        if (!TryReadTable(value, out var table) || !TryReadList(table, out var values))
            return false;

        foreach (var entry in values)
        {
            if (!TryReadText(entry, out var text))
                return false;

            texts.Add(text);
        }

        return true;
    }

    /// <summary>
    /// A value as an author reads it in a message, e.g., a text without quotation marks.
    /// </summary>
    public static string Describe(LuaValue value) => TryReadText(value, out var text) ? text : value.ToString();
}