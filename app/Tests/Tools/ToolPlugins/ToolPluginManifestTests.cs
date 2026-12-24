using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.DependencyInjection;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks how AI Studio reads what a tool plugin declares: its namespace, connections, permissions,
/// collections, and tools.
/// </summary>
/// <remarks>
/// Every test starts from one valid plugin and changes it with a few lines of Lua after its tables,
/// so that each test shows only what it is about. A plugin with any issue keeps the empty manifest.
/// </remarks>
[TestFixture]
public sealed class ToolPluginManifestTests
{
    private const string HEADER = """
        ID = "3b7e9c1a-5d2f-4e8b-a6c4-0f1d2e3b4a5c"
        NAME = "Tools for the tests"
        DESCRIPTION = "Looks up employees."
        VERSION = "1.0.0"
        TYPE = "TOOL"
        AUTHORS = {"MindWork AI"}
        SUPPORT_CONTACT = "MindWork AI"
        SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio"
        CATEGORIES = {"CORE"}
        TARGET_GROUPS = {"EVERYONE"}
        IS_MAINTAINED = true
        DEPRECATION_MESSAGE = ""
        """;

    private const string MANIFEST = """
        NAMESPACE = "acme_hr"
        CONNECTIONS = {
            hr_db = {
                Name = "HR database",
                Fields = {
                    username = { Title = "User name", Required = true },
                    password = { Title = "Password", Secret = true, Required = true },
                },
            },
        }
        COLLECTIONS = {
            employees = {
                Name = "Employees",
                Description = "Looks up the employees of the organization.",
                DescriptionForLLM = "Looks up employees by name.",
                SystemPrompt = [[Answer briefly.]],
                Tools = { "find_employee", "count_employees" },
            },
        }
        TOOLS = {
            find_employee = {
                Title = "Find an employee",
                Description = "Finds an employee by name.",
                DescriptionForLLM = "Finds an employee by name.",
                Confirmation = { "The AI wants to look up the employee '{name}'.", "It searches only the department '{department}'." },
                Effect = "READ",
                TimeoutSeconds = 10,
                Parameters = {
                    type = "object",
                    required = { "name" },
                    properties = {
                        name = { type = "string", description = "The name of the employee." },
                        department = { type = "string", enum = { "HR", "IT" } },
                    },
                },
                Execute = function(args, ctx) return "Found" end,
            },
            count_employees = {
                Title = "Count the employees",
                Description = "Counts the employees.",
                DescriptionForLLM = "Counts the employees.",
                Confirmation = "The AI wants to count the employees.",
                Effect = "READ",
                Execute = function(args, ctx) return "42" end,
            },
        }
        """;

    private const string EMPTY_SCHEMA = """{"type":"object","properties":{},"required":[],"additionalProperties":false}""";

    private static readonly string[] MINIMUM_CONFIDENCES = ["NONE", "UNTRUSTED", "VERY_LOW", "LOW", "MODERATE", "MEDIUM", "HIGH"];

    private static readonly string[] DATA_SECURITIES = ["ALLOW_ANY", "SELF_HOSTED"];

    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void RegisterNoCapability()
    {
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(new ToolPluginCapabilities([])).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreServiceProvider()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    #region Valid plugins

    [Test]
    public async Task AValidPluginDeclaresItsCollectionsAndConnections()
    {
        using var plugin = await LoadAsync();
        var manifest = plugin.Manifest;
        var collection = manifest.Collections.Single();
        var connection = manifest.Connections.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(plugin.IsValid, Is.True);
            Assert.That(manifest.Namespace, Is.EqualTo("acme_hr"));
            Assert.That(manifest.Permissions, Is.Empty);
            Assert.That(manifest.Tools.Select(tool => tool.Id), Is.EqualTo(new[] { "acme_hr__count_employees", "acme_hr__find_employee" }), "The tools are sorted, so that their order never changes the prompt.");
            Assert.That(manifest.Tools.Select(tool => tool.CollectionKey), Is.All.EqualTo("employees"));
            Assert.That(collection.Id, Is.EqualTo("acme_hr__employees"));
            Assert.That(collection.Name, Is.EqualTo("Employees"));
            Assert.That(collection.DescriptionForLLM, Is.EqualTo("Looks up employees by name."));
            Assert.That(collection.SystemPrompt, Is.EqualTo("Answer briefly."));
            Assert.That(collection.ToolKeys, Is.EqualTo(new[] { "find_employee", "count_employees" }));
            Assert.That(collection.MinimumConfidence, Is.Null);
            Assert.That(collection.DataSecurity, Is.Null);
            Assert.That(connection.Key, Is.EqualTo("hr_db"));
            Assert.That(connection.Name, Is.EqualTo("HR database"));
            Assert.That(connection.Fields.Select(field => field.SettingName), Is.EqualTo(new[] { "hr_db.password", "hr_db.username" }));
            Assert.That(connection.Fields.Select(field => field.Title), Is.EqualTo(new[] { "Password", "User name" }));
            Assert.That(connection.Fields.Select(field => field.IsSecret), Is.EqualTo(new[] { true, false }));
            Assert.That(connection.Fields.Select(field => field.IsRequired), Is.All.True);
        }
    }

    [Test]
    public async Task AToolKeepsWhatItDeclares()
    {
        using var plugin = await LoadAsync();
        var tool = plugin.Manifest.Tools.Single(tool => tool.Key is "find_employee");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tool.Title, Is.EqualTo("Find an employee"));
            Assert.That(tool.Description, Is.EqualTo("Finds an employee by name."));
            Assert.That(tool.DescriptionForLLM, Is.EqualTo("Finds an employee by name."));
            Assert.That(tool.Effect, Is.EqualTo(ToolEffect.READ));
            Assert.That(tool.Uses, Is.Empty);
            Assert.That(tool.Timeout, Is.EqualTo(TimeSpan.FromSeconds(10)));
            Assert.That(tool.Parameters.PropertyNames, Is.EqualTo(new[] { "department", "name" }));
            Assert.That(tool.Parameters.RequiredNames, Is.EqualTo(new[] { "name" }));
            Assert.That(tool.Parameters.IsStrict, Is.True, "Strict mode makes the optional arguments of the top level optional by itself.");
            Assert.That(tool.Parameters.Schema.GetRawText(), Is.EqualTo("""{"type":"object","properties":{"department":{"type":"string","enum":["HR","IT"]},"name":{"type":"string","description":"The name of the employee."}},"required":["name"],"additionalProperties":false}"""));
            Assert.That(tool.Confirmation.Select(sentence => sentence.Template), Is.EqualTo(new[] { "The AI wants to look up the employee '{0}'.", "It searches only the department '{0}'." }));
            Assert.That(tool.Confirmation[0].ParameterNames, Is.EqualTo(new[] { "name" }));
            Assert.That(tool.Confirmation[1].ParameterNames, Is.EqualTo(new[] { "department" }));
            Assert.That(tool.Confirmation[0].Text, Is.EqualTo("The AI wants to look up the employee '{name}'."));
        }
    }

    [Test]
    public async Task AToolWithoutParametersAndTimeoutGetsTheDefaults()
    {
        using var plugin = await LoadAsync();
        var tool = plugin.Manifest.Tools.Single(tool => tool.Key is "count_employees");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tool.Timeout, Is.EqualTo(ToolPluginLimits.DEFAULT_TIMEOUT));
            Assert.That(tool.Parameters.Schema.GetRawText(), Is.EqualTo(EMPTY_SCHEMA));
            Assert.That(tool.Parameters.IsStrict, Is.True);
            Assert.That(tool.Parameters.PropertyNames, Is.Empty);
            Assert.That(tool.Confirmation.Single().Template, Is.EqualTo("The AI wants to count the employees."));
            Assert.That(tool.Confirmation.Single().ParameterNames, Is.Empty);
        }
    }

    [Test]
    public async Task AWritingToolDeclaresItsEffect()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Effect = 'WRITE'");

        Assert.That(plugin.Manifest.Tools.Single(tool => tool.Key is "count_employees").Effect, Is.EqualTo(ToolEffect.WRITE), string.Join(" ", plugin.Issues));
    }

    [Test]
    public async Task ATimeoutLongerThanTheHostAllowsIsShortened()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.TimeoutSeconds = 500");

        Assert.That(plugin.Manifest.Tools.Single(tool => tool.Key is "count_employees").Timeout, Is.EqualTo(ToolPluginLimits.MAXIMUM_TIMEOUT), string.Join(" ", plugin.Issues));
    }

    [Test]
    public async Task ACollectionStatesWhichProvidersMaySeeItsData()
    {
        using var plugin = await LoadAsync("""
            COLLECTIONS.employees.MinimumConfidence = 'HIGH'
            COLLECTIONS.employees.DataSecurity = 'SELF_HOSTED'
            """);
        var collection = plugin.Manifest.Collections.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(collection.MinimumConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(collection.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
        }
    }

    [Test]
    public async Task AllMistakesAreReportedAtOnce()
    {
        using var plugin = await LoadAsync("""
            TOOLS.count_employees.Execute = nil
            TOOLS.find_employee.Title = nil
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Does.Contain(ToolPluginIssues.NoExecute("TOOLS.count_employees.Execute")));
            Assert.That(plugin.Issues, Does.Contain(ToolPluginIssues.RequiredText("TOOLS.find_employee.Title")));
            Assert.That(plugin.Manifest, Is.SameAs(ToolPluginManifest.NONE));
        }
    }

    #endregion

    #region Names

    [TestCase("ab")]
    [TestCase("a_")]
    [TestCase("acme_hr")]
    [TestCase("hr2")]
    [TestCase("abcdefghijklmnop")]
    public async Task ANamespaceIsValid(string pluginNamespace)
    {
        using var plugin = await LoadAsync($"NAMESPACE = '{pluginNamespace}'");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(plugin.Manifest.Namespace, Is.EqualTo(pluginNamespace));
            Assert.That(plugin.Manifest.Collections.Single().Id, Is.EqualTo($"{pluginNamespace}__employees"));
        }
    }

    [TestCase("a")]
    [TestCase("abcdefghijklmnopq")]
    [TestCase("Acme")]
    [TestCase("1acme")]
    [TestCase("_acme")]
    [TestCase("acme-hr")]
    [TestCase("acme hr")]
    [TestCase("acmé")]
    [TestCase("")]
    public async Task ANamespaceIsInvalid(string pluginNamespace)
    {
        using var plugin = await LoadAsync($"NAMESPACE = '{pluginNamespace}'");

        AssertIssue(plugin, ToolPluginIssues.InvalidNamespace(pluginNamespace));
    }

    [TestCase("NAMESPACE = nil")]
    [TestCase("NAMESPACE = 42")]
    public async Task APluginWithoutANamespaceIsInvalid(string changes)
    {
        using var plugin = await LoadAsync(changes);

        AssertIssue(plugin, ToolPluginIssues.RequiredText("NAMESPACE"));
    }

    [Test]
    public async Task ANameOfSixtyFourCharactersIsValid()
    {
        // The namespace and the separator take 9 of the 64 characters:
        var key = "c" + new string('x', 54);
        using var plugin = await LoadAsync($"""
            TOOLS.{key} = TOOLS.count_employees
            TOOLS.count_employees = nil
            COLLECTIONS.employees.Tools[2] = '{key}'
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(plugin.Manifest.Tools.Select(tool => tool.Id), Does.Contain($"acme_hr__{key}"));
            Assert.That($"acme_hr__{key}", Has.Length.EqualTo(ToolExecutor.MAX_FUNCTION_NAME_LENGTH));
        }
    }

    [Test]
    public async Task AToolNameOfSixtyFiveCharactersIsInvalid()
    {
        var key = "c" + new string('x', 55);
        using var plugin = await LoadAsync($"""
            TOOLS.{key} = TOOLS.count_employees
            TOOLS.count_employees = nil
            COLLECTIONS.employees.Tools[2] = '{key}'
            """);

        AssertIssue(plugin, ToolPluginIssues.NameTooLong("TOOLS", key, $"acme_hr__{key}", 55));
    }

    [Test]
    public async Task ACollectionNameOfSixtyFiveCharactersIsInvalid()
    {
        var key = "c" + new string('x', 55);
        using var plugin = await LoadAsync($"""
            COLLECTIONS.{key} = COLLECTIONS.employees
            COLLECTIONS.employees = nil
            """);

        AssertIssue(plugin, ToolPluginIssues.NameTooLong("COLLECTIONS", key, $"acme_hr__{key}", 55));
    }

    [TestCase("Count")]
    [TestCase("count__all")]
    [TestCase("_count")]
    [TestCase("count-all")]
    [TestCase("1count")]
    [TestCase("zählen")]
    public async Task AToolKeyIsInvalid(string key)
    {
        using var plugin = await LoadAsync($"TOOLS['{key}'] = TOOLS.count_employees");

        AssertIssue(plugin, ToolPluginIssues.InvalidKey("TOOLS", key));
    }

    [Test]
    public async Task AToolAndACollectionCannotShareAName()
    {
        using var plugin = await LoadAsync("""
            TOOLS.employees = TOOLS.count_employees
            TOOLS.count_employees = nil
            COLLECTIONS.employees.Tools[2] = 'employees'
            """);

        AssertIssue(plugin, ToolPluginIssues.SharedName("employees"));
    }

    #endregion

    #region Tools and collections

    [Test]
    public async Task APluginWithoutToolsIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS = {}");

        AssertIssue(plugin, ToolPluginIssues.NoTools());
    }

    [TestCase("TOOLS")]
    [TestCase("COLLECTIONS")]
    public async Task APluginWithoutATableIsInvalid(string table)
    {
        using var plugin = await LoadAsync($"{table} = nil");

        AssertIssue(plugin, ToolPluginIssues.RequiredTable(table));
    }

    [Test]
    public async Task AToolInNoCollectionIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.extra = TOOLS.count_employees");

        AssertIssue(plugin, ToolPluginIssues.ToolWithoutCollection("extra"));
    }

    [Test]
    public async Task AToolInTwoCollectionsIsInvalid()
    {
        using var plugin = await LoadAsync("""
            COLLECTIONS.others = { Name = 'Others', Description = 'Others.', DescriptionForLLM = 'Others.', Tools = { 'count_employees' } }
            """);

        AssertIssue(plugin, ToolPluginIssues.ToolInTwoCollections("count_employees", "employees", "others"));
    }

    [Test]
    public async Task ACollectionCannotNameAnUndeclaredTool()
    {
        using var plugin = await LoadAsync("COLLECTIONS.employees.Tools[3] = 'fire_employee'");

        AssertIssue(plugin, ToolPluginIssues.UnknownTool("employees", "fire_employee"));
    }

    [Test]
    public async Task ACollectionCannotNameAToolTwice()
    {
        using var plugin = await LoadAsync("COLLECTIONS.employees.Tools[3] = 'count_employees'");

        AssertIssue(plugin, ToolPluginIssues.DuplicateEntry("COLLECTIONS.employees.Tools", "count_employees"));
    }

    [Test]
    public async Task ACollectionWithoutToolsIsInvalid()
    {
        using var plugin = await LoadAsync("""
            COLLECTIONS.others = { Name = 'Others', Description = 'Others.', DescriptionForLLM = 'Others.', Tools = {} }
            """);

        AssertIssue(plugin, ToolPluginIssues.EmptyCollection("others"));
    }

    [TestCase("TOOLS.count_employees.Execute = nil")]
    [TestCase("TOOLS.count_employees.Execute = 'return 42'")]
    public async Task AToolWithoutExecuteIsInvalid(string changes)
    {
        using var plugin = await LoadAsync(changes);

        AssertIssue(plugin, ToolPluginIssues.NoExecute("TOOLS.count_employees.Execute"));
    }

    [TestCase("Title")]
    [TestCase("Description")]
    [TestCase("DescriptionForLLM")]
    [TestCase("Effect")]
    public async Task AToolWithoutARequiredTextIsInvalid(string field)
    {
        using var plugin = await LoadAsync($"TOOLS.count_employees.{field} = nil");

        AssertIssue(plugin, ToolPluginIssues.RequiredText($"TOOLS.count_employees.{field}"));
    }

    [Test]
    public async Task AToolWithAnUnknownEffectIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Effect = 'DELETE'");

        AssertIssue(plugin, ToolPluginIssues.InvalidValue("TOOLS.count_employees.Effect", "DELETE", ["READ", "WRITE"]));
    }

    [Test]
    public async Task AToolWithAnUnknownFieldIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Titel = 'Count'");

        AssertIssueStartingWith(plugin, "The table TOOLS.count_employees has the field 'Titel'");
    }

    [Test]
    public async Task ACollectionWithAnUnknownFieldIsInvalid()
    {
        using var plugin = await LoadAsync("COLLECTIONS.employees.Prompt = 'Answer briefly.'");

        AssertIssueStartingWith(plugin, "The table COLLECTIONS.employees has the field 'Prompt'");
    }

    [TestCase("0")]
    [TestCase("-5")]
    [TestCase("'30'")]
    public async Task AToolWithAnInvalidTimeoutIsInvalid(string timeout)
    {
        using var plugin = await LoadAsync($"TOOLS.count_employees.TimeoutSeconds = {timeout}");

        AssertIssueStartingWith(plugin, "The field TOOLS.count_employees.TimeoutSeconds has the value");
    }

    [Test]
    public async Task ACollectionWithAnInvalidConfidenceIsInvalid()
    {
        using var plugin = await LoadAsync("COLLECTIONS.employees.MinimumConfidence = 'UNKNOWN'");

        AssertIssue(plugin, ToolPluginIssues.InvalidValue("COLLECTIONS.employees.MinimumConfidence", "UNKNOWN", MINIMUM_CONFIDENCES));
    }

    #endregion

    #region Connections

    [Test]
    public async Task AConnectionFieldWithoutTitleIsInvalid()
    {
        using var plugin = await LoadAsync("CONNECTIONS.hr_db.Fields.username.Title = nil");

        AssertIssue(plugin, ToolPluginIssues.RequiredText("CONNECTIONS.hr_db.Fields.username.Title"));
    }

    [Test]
    public async Task AConnectionFieldWhichIsNeitherTrueNorFalseIsInvalid()
    {
        using var plugin = await LoadAsync("CONNECTIONS.hr_db.Fields.password.Secret = 'yes'");

        AssertIssue(plugin, ToolPluginIssues.Boolean("CONNECTIONS.hr_db.Fields.password.Secret"));
    }

    [Test]
    public async Task AConnectionWithoutFieldsIsInvalid()
    {
        using var plugin = await LoadAsync("CONNECTIONS.hr_db.Fields = nil");

        AssertIssue(plugin, ToolPluginIssues.RequiredTable("CONNECTIONS.hr_db.Fields"));
    }

    [Test]
    public async Task APluginWithoutConnectionsIsValid()
    {
        using var plugin = await LoadAsync("CONNECTIONS = nil");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(plugin.Manifest.Connections, Is.Empty);
        }
    }

    #endregion

    #region Permissions

    [Test]
    public async Task APermissionNeedsANewerVersion()
    {
        using var plugin = await LoadAsync("""
            PERMISSIONS = { hr_read = { Kind = 'SQL', Justification = 'Reads the employees.' } }
            """);

        AssertIssue(plugin, ToolPluginIssues.UnknownKind("hr_read", "SQL"));
    }

    [Test]
    public async Task AToolCannotUseAnUndeclaredPermission()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Uses = { 'hr_write' }");

        AssertIssue(plugin, ToolPluginIssues.UnknownPermission("count_employees", "hr_write"));
    }

    [Test]
    public async Task AToolCannotUseAPermissionTwice()
    {
        using var plugin = await LoadAsync("""
            PERMISSIONS = { hr_read = { Kind = 'SQL' } }
            TOOLS.count_employees.Uses = { 'hr_read', 'hr_read' }
            """);

        AssertIssue(plugin, ToolPluginIssues.DuplicateEntry("TOOLS.count_employees.Uses", "hr_read"));
    }

    [Test]
    public async Task ACollectionWhoseToolsUsePermissionsStatesConfidenceAndSecurity()
    {
        using var plugin = await LoadAsync("""
            PERMISSIONS = { hr_read = { Kind = 'SQL' } }
            TOOLS.count_employees.Uses = { 'hr_read' }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Does.Contain(ToolPluginIssues.CollectionNeedsField("employees", "MinimumConfidence", MINIMUM_CONFIDENCES)));
            Assert.That(plugin.Issues, Does.Contain(ToolPluginIssues.CollectionNeedsField("employees", "DataSecurity", DATA_SECURITIES)));
        }
    }

    [Test]
    public async Task ACollectionWhichStatesConfidenceAndSecurityMayUsePermissions()
    {
        using var plugin = await LoadAsync("""
            PERMISSIONS = { hr_read = { Kind = 'SQL' } }
            TOOLS.count_employees.Uses = { 'hr_read' }
            COLLECTIONS.employees.MinimumConfidence = 'MEDIUM'
            COLLECTIONS.employees.DataSecurity = 'SELF_HOSTED'
            """);

        // Without a capability for its kind, the permission still needs a newer version:
        Assert.That(plugin.Issues, Is.EqualTo(new[] { ToolPluginIssues.UnknownKind("hr_read", "SQL") }));
    }

    #endregion

    #region Parameters

    [Test]
    public async Task EmptyPropertiesStayAnObjectAndEmptyRequiredStaysAList()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = {}, required = {} }");

        Assert.That(CountEmployees(plugin).Parameters.Schema.GetRawText(), Is.EqualTo(EMPTY_SCHEMA), string.Join(" ", plugin.Issues));
    }

    [Test]
    public async Task EveryObjectRefusesAdditionalProperties()
    {
        using var plugin = await LoadAsync("""
            TOOLS.count_employees.Parameters = {
                type = 'object',
                required = { 'filter', 'tags' },
                properties = {
                    filter = { type = 'object', required = { 'city' }, properties = { city = { type = 'string' } } },
                    tags = { type = 'array', items = { type = 'string' } },
                },
            }
            """);
        var parameters = CountEmployees(plugin).Parameters;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parameters.Schema.GetRawText(), Is.EqualTo("""{"type":"object","properties":{"filter":{"type":"object","properties":{"city":{"type":"string"}},"required":["city"],"additionalProperties":false},"tags":{"type":"array","items":{"type":"string"}}},"required":["filter","tags"],"additionalProperties":false}"""));
            Assert.That(parameters.IsStrict, Is.True);
        }
    }

    [Test]
    public async Task ANestedObjectWithAnOptionalPropertyIsNotStrict()
    {
        using var plugin = await LoadAsync("""
            TOOLS.count_employees.Parameters = {
                type = 'object',
                required = { 'filter' },
                properties = {
                    filter = { type = 'object', properties = { city = { type = 'string' } } },
                },
            }
            """);

        Assert.That(CountEmployees(plugin).Parameters.IsStrict, Is.False, string.Join(" ", plugin.Issues));
    }

    [TestCase("{ type = 'string', minLength = 1 }", "\"minLength\":1")]
    [TestCase("{ type = 'string', maxLength = 100 }", "\"maxLength\":100")]
    [TestCase("{ type = 'integer', minimum = 0 }", "\"minimum\":0")]
    [TestCase("{ type = 'number', maximum = 2.5 }", "\"maximum\":2.5")]
    public async Task ALimitKeepsTheSchemaButIsNotStrict(string property, string expectedJson)
    {
        using var plugin = await LoadAsync($"TOOLS.count_employees.Parameters = {{ type = 'object', properties = {{ value = {property} }} }}");
        var parameters = CountEmployees(plugin).Parameters;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parameters.Schema.GetRawText(), Does.Contain(expectedJson));
            Assert.That(parameters.IsStrict, Is.False);
        }
    }

    [Test]
    public async Task AnIntegerEnumIsWrittenAsWholeNumbers()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { level = { type = 'integer', enum = { 1, 2, 3 } } } }");

        Assert.That(CountEmployees(plugin).Parameters.Schema.GetRawText(), Does.Contain("""{"type":"integer","enum":[1,2,3]}"""), string.Join(" ", plugin.Issues));
    }

    [Test]
    public async Task AnUnknownKeywordIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { name = { type = 'string', pattern = '^a' } } }");

        AssertIssueStartingWith(plugin, "The schema TOOLS.count_employees.Parameters.properties.name has the keyword 'pattern'");
    }

    [TestCase("{ type = 'string', minimum = 1 }", "minimum", "string")]
    [TestCase("{ type = 'integer', maxLength = 5 }", "maxLength", "integer")]
    [TestCase("{ type = 'boolean', enum = { true } }", "enum", "boolean")]
    [TestCase("{ type = 'string', items = { type = 'string' } }", "items", "string")]
    public async Task AKeywordWhichDoesNotFitTheTypeIsInvalid(string property, string keyword, string type)
    {
        using var plugin = await LoadAsync($"TOOLS.count_employees.Parameters = {{ type = 'object', properties = {{ value = {property} }} }}");

        AssertIssue(plugin, ToolPluginIssues.KeywordDoesNotFitType("TOOLS.count_employees.Parameters.properties.value", keyword, type));
    }

    [Test]
    public async Task ASchemaWithoutTypeIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { name = { description = 'The name.' } } }");

        AssertIssue(plugin, ToolPluginIssues.RequiredText("TOOLS.count_employees.Parameters.properties.name.type"));
    }

    [Test]
    public async Task ASchemaWithAnUnknownTypeIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { day = { type = 'date' } } }");

        AssertIssueStartingWith(plugin, "The field TOOLS.count_employees.Parameters.properties.day.type has the value 'date'");
    }

    [Test]
    public async Task TheParametersAreAnObject()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'string' }");

        AssertIssue(plugin, ToolPluginIssues.ParametersNoObject("TOOLS.count_employees.Parameters", "string"));
    }

    [Test]
    public async Task AnArrayWithoutItemsIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { tags = { type = 'array' } } }");

        AssertIssue(plugin, ToolPluginIssues.RequiredTable("TOOLS.count_employees.Parameters.properties.tags.items"));
    }

    [Test]
    public async Task ARequiredNameWhichIsNoPropertyIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', required = { 'nmae' }, properties = { name = { type = 'string' } } }");

        AssertIssue(plugin, ToolPluginIssues.UnknownRequiredProperty("TOOLS.count_employees.Parameters.required", "nmae"));
    }

    [Test]
    public async Task APropertyNameWithAHyphenIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { ['first-name'] = { type = 'string' } } }");

        AssertIssue(plugin, ToolPluginIssues.InvalidPropertyName("TOOLS.count_employees.Parameters.properties", "first-name"));
    }

    [Test]
    public async Task AMinimumLengthGreaterThanTheMaximumIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { name = { type = 'string', minLength = 5, maxLength = 2 } } }");

        AssertIssue(plugin, ToolPluginIssues.GreaterThan("TOOLS.count_employees.Parameters.properties.name.minLength", "TOOLS.count_employees.Parameters.properties.name.maxLength"));
    }

    [TestCase("1.5")]
    [TestCase("-1")]
    [TestCase("'10'")]
    public async Task ALengthWhichIsNoWholeNumberIsInvalid(string length)
    {
        using var plugin = await LoadAsync($"TOOLS.count_employees.Parameters = {{ type = 'object', properties = {{ name = {{ type = 'string', maxLength = {length} }} }} }}");

        AssertIssueStartingWith(plugin, "The field TOOLS.count_employees.Parameters.properties.name.maxLength has the value");
    }

    [Test]
    public async Task AnEmptyEnumIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.count_employees.Parameters = { type = 'object', properties = { level = { type = 'string', enum = {} } } }");

        AssertIssue(plugin, ToolPluginIssues.EmptyEnum("TOOLS.count_employees.Parameters.properties.level.enum"));
    }

    [TestCase("{ type = 'integer', enum = { 1, 2.5 } }")]
    [TestCase("{ type = 'string', enum = { 'HR', 42 } }")]
    [TestCase("{ type = 'number', enum = { 1, 'two' } }")]
    public async Task AnEnumValueOfAnotherTypeIsInvalid(string property)
    {
        using var plugin = await LoadAsync($"TOOLS.count_employees.Parameters = {{ type = 'object', properties = {{ level = {property} }} }}");

        AssertIssueStartingWith(plugin, "The field TOOLS.count_employees.Parameters.properties.level.enum holds the value");
    }

    [Test]
    public async Task ASchemaNestedAsDeeplyAsAllowedIsValid()
    {
        using var plugin = await LoadAsync(Nested(ToolPluginLimits.MAX_SCHEMA_DEPTH));

        Assert.That(plugin.Issues, Is.Empty);
    }

    [Test]
    public async Task ASchemaNestedTooDeeplyIsInvalid()
    {
        using var plugin = await LoadAsync(Nested(ToolPluginLimits.MAX_SCHEMA_DEPTH + 1));

        AssertIssueContaining(plugin, $"is nested more than {ToolPluginLimits.MAX_SCHEMA_DEPTH} levels deep");
    }

    [Test]
    public async Task ASchemaWhichContainsItselfIsInvalid()
    {
        using var plugin = await LoadAsync("""
            local node = { type = 'object' }
            node.properties = { inner = node }
            TOOLS.count_employees.Parameters = node
            """);

        AssertIssueContaining(plugin, $"is nested more than {ToolPluginLimits.MAX_SCHEMA_DEPTH} levels deep");
    }

    #endregion

    #region Confirmation

    [TestCase("TOOLS.find_employee.Confirmation = nil")]
    [TestCase("TOOLS.find_employee.Confirmation = ''")]
    [TestCase("TOOLS.find_employee.Confirmation = '   '")]
    [TestCase("TOOLS.find_employee.Confirmation = {}")]
    [TestCase("TOOLS.find_employee.Confirmation = 42")]
    public async Task AToolWithoutConfirmationIsInvalid(string changes)
    {
        using var plugin = await LoadAsync(changes);

        AssertIssue(plugin, ToolPluginIssues.MissingConfirmation("TOOLS.find_employee.Confirmation"));
    }

    [TestCase("42")]
    [TestCase("''")]
    public async Task ASentenceWhichIsNoTextIsInvalid(string sentence)
    {
        using var plugin = await LoadAsync($"TOOLS.find_employee.Confirmation = {{ \"Looks up '{{name}}'.\", {sentence} }}");

        AssertIssue(plugin, ToolPluginIssues.InvalidSentence("TOOLS.find_employee.Confirmation[2]"));
    }

    [Test]
    public async Task AnUnknownPlaceholderIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = \"Looks up '{nmae}'.\"");

        AssertIssue(plugin, ToolPluginIssues.UnknownPlaceholder("TOOLS.find_employee.Confirmation", "nmae"));
    }

    [Test]
    public async Task FaultyParametersGiveNoIssuesForThePlaceholders()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Parameters = 42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Not.Empty);
            Assert.That(plugin.Issues, Has.None.EqualTo(ToolPluginIssues.UnknownPlaceholder("TOOLS.find_employee.Confirmation[1]", "name")), "The issue of the parameters is the one to fix.");
            Assert.That(plugin.Issues, Has.None.EqualTo(ToolPluginIssues.UnknownPlaceholder("TOOLS.find_employee.Confirmation[2]", "department")));
            AssertNoManifest(plugin);
        }
    }

    [Test]
    public async Task APlaceholderForANestedParameterIsInvalid()
    {
        using var plugin = await LoadAsync("""
            TOOLS.count_employees.Parameters = { type = 'object', required = { 'filter' }, properties = { filter = { type = 'object', required = { 'city' }, properties = { city = { type = 'string' } } } } }
            TOOLS.count_employees.Confirmation = "Counts the employees in '{city}'."
            """);

        AssertIssue(plugin, ToolPluginIssues.UnknownPlaceholder("TOOLS.count_employees.Confirmation", "city"));
    }

    [Test]
    public async Task TheFirstSentenceNamesNoOptionalParameter()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = { \"Looks up the department '{department}'.\", \"Looks up '{name}'.\" }");

        AssertIssue(plugin, ToolPluginIssues.OptionalParameterInFirstSentence("TOOLS.find_employee.Confirmation[1]", "department"));
    }

    [TestCase("Looks up {name")]
    [TestCase("Looks up name}")]
    [TestCase("Looks up {{name}")]
    [TestCase("Looks up {name}}")]
    [TestCase("Looks up {na{name}")]
    public async Task ASingleBraceIsInvalid(string sentence)
    {
        using var plugin = await LoadAsync($"TOOLS.find_employee.Confirmation = \"{sentence}\"");

        AssertIssue(plugin, ToolPluginIssues.SingleBrace("TOOLS.find_employee.Confirmation"));
    }

    [Test]
    public async Task ASentenceOfThreeHundredCharactersIsValid()
    {
        // "Looks up '{name}' " has 18 characters:
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = \"Looks up '{name}' " + new string('x', 282) + "\"");

        Assert.That(plugin.Issues, Is.Empty);
    }

    [Test]
    public async Task ASentenceOfThreeHundredAndOneCharactersIsInvalid()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = \"Looks up '{name}' " + new string('x', 283) + "\"");

        AssertIssue(plugin, ToolPluginIssues.SentenceTooLong("TOOLS.find_employee.Confirmation", ToolPluginLimits.MAX_CONFIRMATION_SENTENCE_LENGTH + 1));
    }

    [Test]
    public async Task TheLengthOfASentenceCountsAnEmojiOnce()
    {
        // "Looks up '{name}' " has 18 characters, and every emoji takes two UTF-16 units:
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = \"Looks up '{name}' " + string.Concat(Enumerable.Repeat("😀", 282)) + "\"");

        Assert.That(plugin.Issues, Is.Empty);
    }

    [Test]
    public async Task TwoBracesWriteOneBrace()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = \"Looks up {{literally}} '{name}'.\"");
        var sentence = FindEmployee(plugin).Confirmation.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(sentence.Template, Is.EqualTo("Looks up {{literally}} '{0}'."));
            Assert.That(sentence.ParameterNames, Is.EqualTo(new[] { "name" }));
        }
    }

    [Test]
    public async Task ARepeatedPlaceholderKeepsItsNumber()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = \"Looks up '{name}', and '{name}' once more.\"");
        var sentence = FindEmployee(plugin).Confirmation.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(sentence.Template, Is.EqualTo("Looks up '{0}', and '{0}' once more."));
            Assert.That(sentence.ParameterNames, Is.EqualTo(new[] { "name" }));
        }
    }

    [Test]
    public async Task ThePlaceholdersOfASentenceAreNumberedInTheirOrder()
    {
        using var plugin = await LoadAsync("TOOLS.find_employee.Confirmation = { \"Looks up '{name}'.\", \"It searches '{department}' for '{name}'.\" }");
        var sentence = FindEmployee(plugin).Confirmation[1];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Is.Empty);
            Assert.That(sentence.Template, Is.EqualTo("It searches '{0}' for '{1}'."));
            Assert.That(sentence.ParameterNames, Is.EqualTo(new[] { "department", "name" }));
        }
    }

    #endregion

    /// <summary>
    /// Loads the valid plugin, changed by the given Lua code.
    /// </summary>
    private static async Task<PluginTools> LoadAsync(string changes = "")
    {
        var plugin = await PluginFactory.Load(null, $"{HEADER}\n{MANIFEST}\n{changes}");
        Assert.That(plugin, Is.TypeOf<PluginTools>(), string.Join(" ", plugin.Issues));
        return (PluginTools)plugin;
    }

    private static ToolPluginTool CountEmployees(PluginTools plugin) => plugin.Manifest.Tools.Single(tool => tool.Key is "count_employees");

    private static ToolPluginTool FindEmployee(PluginTools plugin) => plugin.Manifest.Tools.Single(tool => tool.Key is "find_employee");

    /// <summary>
    /// Lua code which gives the tool count_employees parameters nested as deeply as given.
    /// </summary>
    private static string Nested(int depth) => $$"""
        local node = { type = 'string' }
        for _ = 1, {{depth}} do node = { type = 'object', required = { 'inner' }, properties = { inner = node } } end
        TOOLS.count_employees.Parameters = node
        """;

    private static void AssertIssue(PluginTools plugin, string issue)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Does.Contain(issue));
            AssertNoManifest(plugin);
        }
    }

    private static void AssertIssueStartingWith(PluginTools plugin, string start)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Has.Some.StartsWith(start));
            AssertNoManifest(plugin);
        }
    }

    private static void AssertIssueContaining(PluginTools plugin, string part)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Issues, Has.Some.Contains(part));
            AssertNoManifest(plugin);
        }
    }

    private static void AssertNoManifest(PluginTools plugin)
    {
        Assert.That(plugin.IsValid, Is.False);
        Assert.That(plugin.Manifest, Is.SameAs(ToolPluginManifest.NONE), "A plugin with an issue offers nothing of what it declares.");
    }
}