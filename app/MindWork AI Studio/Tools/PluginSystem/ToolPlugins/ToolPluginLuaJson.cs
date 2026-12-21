using System.Text.Json;
using System.Text.Json.Nodes;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Converts the arguments of a call into Lua, and the result of a call into JSON.
/// </summary>
/// <remarks>
/// Lua knows tables only. A JSON object becomes a table with names as keys, a list one with the
/// keys 1, 2, 3, …, and null becomes nil, which is the same as leaving the value out.<br/><br/>
/// The way back reads a table as a list when its keys are 1, 2, 3, … without a gap, and as an object
/// when all of its keys are strings; an empty table becomes an empty list. The properties of an
/// object are sorted, so that the same result reads the same in every request. What JSON cannot
/// hold, such as a function, a number which is not finite, or a table which mixes both kinds of keys,
/// ends the call with an error which says where it is. Every string, the names included, loses the
/// secrets of the call.
/// </remarks>
internal static class ToolPluginLuaJson
{
    /// <summary>
    /// Converts a JSON value into Lua.
    /// </summary>
    /// <param name="value">The value, such as the arguments of a call.</param>
    /// <returns>The value in Lua.</returns>
    public static LuaValue ToLua(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var table = new LuaTable();
                foreach (var property in value.EnumerateObject())
                    if (property.Value.ValueKind is not JsonValueKind.Null)
                        table[property.Name] = ToLua(property.Value);

                return table;

            case JsonValueKind.Array:
                var list = new LuaTable();
                var position = 1;
                foreach (var item in value.EnumerateArray())
                    list[position++] = ToLua(item);

                return list;

            case JsonValueKind.String:
                return value.GetString() ?? string.Empty;

            case JsonValueKind.Number:
                return value.GetDouble();

            case JsonValueKind.True:
                return true;

            case JsonValueKind.False:
                return false;

            default:
                return LuaValue.Nil;
        }
    }

    /// <summary>
    /// Converts a value a plugin returned into JSON.
    /// </summary>
    /// <remarks>
    /// Throws a ToolPluginExecutionException when the value holds something JSON cannot hold, or more
    /// than the limits allow, see MAX_RESULT_DEPTH and MAX_RESULT_VALUES.
    /// </remarks>
    /// <param name="value">The value.</param>
    /// <param name="path">Where the value is in the result, such as json, for the errors.</param>
    /// <param name="redactor">The redactor of the call.</param>
    /// <returns>The value as JSON, or null for nil.</returns>
    public static JsonNode? FromLua(LuaValue value, string path, SecretRedactor redactor) => new Conversion(redactor).Convert(value, path, 0);

    /// <summary>
    /// One conversion into JSON, counting the values on its way.
    /// </summary>
    private sealed class Conversion(SecretRedactor redactor)
    {
        private int values;

        public JsonNode? Convert(LuaValue value, string path, int depth)
        {
            if (++this.values > ToolPluginLimits.MAX_RESULT_VALUES)
                throw this.Error($"The result holds more than {ToolPluginLimits.MAX_RESULT_VALUES} values.");

            switch (value.Type)
            {
                case LuaValueType.Nil:
                    return null;

                case LuaValueType.Boolean:
                    return JsonValue.Create(value.Read<bool>());

                case LuaValueType.Number:
                    var number = value.Read<double>();
                    if (!double.IsFinite(number))
                        throw this.Error($"{path} is {value}, a number JSON cannot hold.");

                    return JsonValue.Create(number);

                case LuaValueType.String:
                    return JsonValue.Create(redactor.Redact(value.Read<string>()));

                case LuaValueType.Table:
                    if (depth >= ToolPluginLimits.MAX_RESULT_DEPTH)
                        throw this.Error($"{path} nests deeper than {ToolPluginLimits.MAX_RESULT_DEPTH} levels. A table which contains itself does that as well.");

                    return this.ConvertTable(value.Read<LuaTable>(), path, depth);

                default:
                    throw this.Error($"{path} is a {Describe(value.Type)}, which AI Studio cannot pass on. Return only strings, numbers, booleans, and tables of them.");
            }
        }

        private JsonNode ConvertTable(LuaTable table, string path, int depth)
        {
            var entries = ToolPluginLuaValues.Entries(table);
            if (entries.Count is 0)
                return new JsonArray();

            if (entries.All(entry => entry.Key.Type is LuaValueType.String))
            {
                var jsonObject = new JsonObject();
                foreach (var (key, value) in entries.OrderBy(entry => entry.Key.Read<string>(), StringComparer.Ordinal))
                {
                    var name = key.Read<string>();
                    var converted = this.Convert(value, $"{path}.{name}", depth + 1);
                    jsonObject[redactor.Redact(name)] = converted;
                }

                return jsonObject;
            }

            if (!ToolPluginLuaValues.TryReadList(table, out var items))
                throw this.Error($"The table {path} mixes keys: a list in JSON has the keys 1, 2, 3, … without a gap, and an object has names as keys.");

            var jsonArray = new JsonArray();
            for (var position = 0; position < items.Count; position++)
                jsonArray.Add(this.Convert(items[position], $"{path}[{position + 1}]", depth + 1));

            return jsonArray;
        }

        private ToolPluginExecutionException Error(string problem) => ToolPluginExecutionException.Of($"The tool plugin returned a result AI Studio cannot pass on: {problem}", redactor);

        private static string Describe(LuaValueType type) => type switch
        {
            LuaValueType.Function => "function",
            LuaValueType.Thread => "coroutine",
            LuaValueType.LightUserData or LuaValueType.UserData => "userdata",
            _ => type.ToString().ToLowerInvariant(),
        };
    }
}