using AIStudio.Tools.ToolCallingSystem;

using SharedTools;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// The issues the host reports about the tables of a tool plugin.
/// </summary>
/// <remarks>
/// Each issue names where in the plugin it is, as a path such as TOOLS.find_employee.Confirmation,
/// what the plugin wrote there, what would be valid, and what its author can do. The path is data
/// and stays as the plugin wrote it, so that its author finds the place in every language.
/// </remarks>
internal static class ToolPluginIssues
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginIssues).Namespace, nameof(ToolPluginIssues));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ToolPluginIssues).Namespace, nameof(ToolPluginIssues));

    public static string Link(string relativePath) => string.Format(TA("The plugin contains the link '{0}'. A tool plugin contains no symbolic links and no junctions, so that it runs exactly what was approved. Please replace the link with a copy of the file or folder it leads to."), relativePath);

    public static string SameName(string relativePath) => string.Format(TA("The plugin contains two files named '{0}', written in two different Unicode normalizations. Please rename one of them."), relativePath);

    public static string ChangedWhileReading(string relativePath) => string.Format(TB("The file '{0}' changed while AI Studio read it. AI Studio loads the plugin again once its files no longer change."), relativePath);

    public static string ChangedWhileLoading() => TB("The file plugin.lua changed while AI Studio loaded the plugin. AI Studio loads the plugin again once its files no longer change.");

    public static string FilesNotReadable(string reason) => string.Format(TB("AI Studio could not read the files of the plugin: {0}"), reason);

    public static string TooManyFiles() => string.Format(TA("The plugin has more than {0} files, the most a tool plugin may have. Please remove the files it does not need."), ToolPluginFileLimits.MAX_FILES);

    public static string PluginTooLarge(long size) => string.Format(TA("The files of the plugin take {0} together, and those of a tool plugin take at most {1}. Please remove the files it does not need."), size.FileSize(), ToolPluginFileLimits.MAX_PLUGIN_SIZE.FileSize());

    public static string LuaFileTooLarge(string relativePath, long size) => string.Format(TA("The Lua file '{0}' takes {1}, and a Lua file of a tool plugin takes at most {2}. Please split it into several files."), relativePath, size.FileSize(), ToolPluginFileLimits.MAX_LUA_FILE_SIZE.FileSize());

    public static string LuaTooLarge(long size) => string.Format(TA("The Lua files of the plugin take {0} together, and those of a tool plugin take at most {1}. Please make the plugin smaller."), size.FileSize(), ToolPluginFileLimits.MAX_LUA_SIZE.FileSize());

    public static string NoUtf8(string relativePath) => string.Format(TA("The Lua file '{0}' is not valid UTF-8. Please save it as UTF-8."), relativePath);

    public static string SnapshotDidNotRun(string reason) => string.Format(TB("The plugin could not run from the copy of its files which AI Studio keeps: {0} The name of a module in require has to match the name of its file exactly, also in upper and lower case, and uses forward slashes."), reason);

    public static string RequiredText(string path) => string.Format(TA("The field {0} is missing or is not a text. Please add it as a text which is not empty."), path);

    public static string OptionalText(string path) => string.Format(TA("The field {0} is not a text. Please write it as a text, or leave it out."), path);

    public static string RequiredTable(string path) => string.Format(TA("The field {0} is missing or is not a table. Please add it as a table."), path);

    public static string OptionalTable(string path) => string.Format(TA("The field {0} is not a table. Please write it as a table, or leave it out."), path);

    public static string RequiredList(string path) => string.Format(TA("The field {0} is missing or is not a list of texts. Please add it as a list of texts."), path);

    public static string OptionalList(string path) => string.Format(TA("The field {0} is not a list of texts. Please write it as a list of texts, or leave it out."), path);

    public static string NoListOfValues(string path) => string.Format(TA("The field {0} is not a list of values. Please write it as a list of values, or leave it out."), path);

    public static string Boolean(string path) => string.Format(TA("The field {0} is neither true nor false. Please write true or false, or leave it out."), path);

    public static string InvalidValue(string path, string value, IEnumerable<string> validValues) => string.Format(TA("The field {0} has the value '{1}', which is not valid. Valid values are {2}. Please use one of them."), path, value, string.Join(", ", validValues));

    public static string UnknownField(string path, string field, IEnumerable<string> knownFields) => string.Format(TA("The table {0} has the field '{1}', which tool plugins do not know. Known fields are {2}. Please correct or remove it."), path, field, string.Join(", ", knownFields));

    public static string DuplicateEntry(string path, string entry) => string.Format(TA("The field {0} names '{1}' twice. Please remove one of them."), path, entry);

    public static string InvalidNamespace(string value) => string.Format(TA("The field NAMESPACE has the value '{0}'. A namespace starts with a lowercase letter, followed by 1 to 15 lowercase letters, digits, or underscores. Please choose such a namespace, and keep it once your plugin is in use: the selections and settings of its users refer to it."), value);

    public static string InvalidKey(string path, string key) => string.Format(TA("The table {0} has the key '{1}'. A key starts with a lowercase letter, followed by lowercase letters, digits, or single underscores, and has at most {2} characters. Please rename it."), path, key, ToolPluginLimits.MAX_KEY_LENGTH);

    public static string NameTooLong(string path, string key, string name, int maxKeyLength) => string.Format(TA("The key '{1}' of the table {0} is too long for the namespace: the name '{2}' has {3} characters, and the name of a tool or collection has at most {4}. Please shorten the key to at most {5} characters."), path, key, name, name.Length, ToolExecutor.MAX_FUNCTION_NAME_LENGTH, maxKeyLength);

    public static string SharedName(string key) => string.Format(TA("The tables TOOLS and COLLECTIONS both have the key '{0}', but a tool and a collection cannot share a name. Please rename one of them."), key);

    public static string NoTools() => TA("The table TOOLS declares no tool. Please add at least one tool.");

    public static string NoExecute(string path) => string.Format(TA("The field {0} is missing or is not a function. Please add the function which runs the tool, as Execute = function(args, ctx) followed by its code and end."), path);

    public static string ToolWithoutCollection(string toolKey) => string.Format(TA("The tool '{0}' belongs to no collection. Please add it to the field Tools of exactly one collection."), toolKey);

    public static string ToolInTwoCollections(string toolKey, string firstCollectionKey, string secondCollectionKey) => string.Format(TA("The tool '{0}' belongs to the collections '{1}' and '{2}', but a tool belongs to exactly one collection. Please remove it from one of them."), toolKey, firstCollectionKey, secondCollectionKey);

    public static string UnknownTool(string collectionKey, string toolKey) => string.Format(TA("The collection '{0}' names the tool '{1}', which the table TOOLS does not declare. Please declare the tool, or remove it from the collection."), collectionKey, toolKey);

    public static string EmptyCollection(string collectionKey) => string.Format(TA("The collection '{0}' has no tools. Please add at least one tool, or remove the collection."), collectionKey);

    public static string UnknownPermission(string toolKey, string permissionKey) => string.Format(TA("The tool '{0}' uses the permission '{1}', which the table PERMISSIONS does not declare. Please declare the permission, or remove it from Uses."), toolKey, permissionKey);

    public static string UnknownKind(string permissionKey, string kind) => string.Format(TA("The permission '{0}' has the kind '{1}', which needs a newer version of AI Studio. Please update AI Studio, or remove the permission."), permissionKey, kind);

    public static string PermissionIsNoData(string permissionKey) => string.Format(TA("The permission '{0}' holds something other than texts, numbers, true or false, and tables of them. Please remove it."), permissionKey);

    public static string UnknownConnection(string permissionKey, string connectionKey) => string.Format(TA("The permission '{0}' names the connection '{1}', which the table CONNECTIONS does not declare. Please declare the connection, or correct its name."), permissionKey, connectionKey);

    public static string CollectionNeedsField(string collectionKey, string field, IEnumerable<string> validValues) => string.Format(TA("The collection '{0}' has tools which use permissions, so it has to state the field {1}. Valid values are {2}. Please add it."), collectionKey, field, string.Join(", ", validValues));

    public static string InvalidTimeout(string path, string value, double defaultSeconds) => string.Format(TA("The field {0} has the value '{1}', which is not a number of seconds greater than 0. Please correct it, or leave it out for {2} seconds."), path, value, defaultSeconds);

    public static string UnknownKeyword(string path, string keyword, IEnumerable<string> keywords) => string.Format(TA("The schema {0} has the keyword '{1}', which tool plugins do not support. Supported keywords are {2}. Please remove it."), path, keyword, string.Join(", ", keywords));

    public static string KeywordDoesNotFitType(string path, string keyword, string type) => string.Format(TA("The schema {0} has the keyword '{1}', which does not fit its type '{2}'. Please remove the keyword, or change the type."), path, keyword, type);

    public static string InvalidPropertyName(string path, string name) => string.Format(TA("The table {0} has the property '{1}'. The name of a property starts with a letter or an underscore, followed by letters, digits, or underscores, and has at most {2} characters. Please rename it."), path, name, ToolPluginLimits.MAX_KEY_LENGTH);

    public static string UnknownRequiredProperty(string path, string name) => string.Format(TA("The field {0} names '{1}', which is not a property of this object. Please declare the property, or remove the name."), path, name);

    public static string NoWholeNumber(string path, string value) => string.Format(TA("The field {0} has the value '{1}', which is not a whole number of 0 or more. Please correct it."), path, value);

    public static string NoNumber(string path) => string.Format(TA("The field {0} is not a number. Please write it as a number, or leave it out."), path);

    public static string GreaterThan(string path, string otherPath) => string.Format(TA("The field {0} is greater than the field {1}. Please correct one of them."), path, otherPath);

    public static string EmptyEnum(string path) => string.Format(TA("The field {0} lists no value. Please list at least one value, or leave it out."), path);

    public static string EnumValueOfAnotherType(string path, string value, string type) => string.Format(TA("The field {0} holds the value '{1}', which is not a value of the type '{2}'. Please correct or remove it."), path, value, type);

    public static string SchemaTooDeep(string path) => string.Format(TA("The schema {0} is nested more than {1} levels deep. Please flatten it."), path, ToolPluginLimits.MAX_SCHEMA_DEPTH);

    public static string ParametersNoObject(string path, string type) => string.Format(TA("The field {0} has the type '{1}', but the parameters of a tool are an object. Please describe them with the type object."), path, type);

    public static string MissingConfirmation(string path) => string.Format(TA("The field {0} is missing or empty. Every tool describes in whole sentences what a call will do, as a text or a list of texts. Please add it."), path);

    public static string InvalidSentence(string path) => string.Format(TA("The field {0} is not a text, or it is empty. Please write each sentence as a text."), path);

    public static string SentenceTooLong(string path, int length) => string.Format(TA("The sentence {0} has {1} characters, and a sentence has at most {2}. Please shorten it, or split it into several sentences."), path, length, ToolPluginLimits.MAX_CONFIRMATION_SENTENCE_LENGTH);

    public static string UnknownPlaceholder(string path, string name) => string.Format(TA("The sentence {0} has a placeholder for '{1}', which is not a parameter of the tool. A placeholder names a parameter at the top level of Parameters. Please correct the name."), path, name);

    public static string SingleBrace(string path) => string.Format(TA("The sentence {0} has a single brace which opens or closes no placeholder. Please write two braces for a brace of its own."), path);

    public static string OptionalParameterInFirstSentence(string path, string name) => string.Format(TA("The first sentence {0} names the optional parameter '{1}'. The first sentence always appears, so it names required parameters only. Please move the parameter into another sentence, or make it required."), path, name);
}