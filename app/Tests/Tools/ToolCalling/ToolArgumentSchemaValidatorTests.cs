using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the arguments of tools which come with a schema only, such as the tools of plugins.
/// </summary>
/// <remarks>
/// The refusals go back to the model, which tries again. They name the argument, what arrived, what
/// would have been right, and for an optional argument that leaving it out works as well, in the
/// words of ToolArgumentReader.
/// </remarks>
[TestFixture]
public sealed class ToolArgumentSchemaValidatorTests
{
    private const string SCHEMA = """
        {
          "type": "object",
          "properties": {
            "name": { "type": "string", "minLength": 2, "maxLength": 5 },
            "count": { "type": "integer", "minimum": 1, "maximum": 10 },
            "ratio": { "type": "number" },
            "exact": { "type": "boolean" },
            "kind": { "type": "string", "enum": ["person", "team"] },
            "tags": { "type": "array", "items": { "type": "string" } },
            "filter": {
              "type": "object",
              "properties": { "city": { "type": "string" } },
              "required": ["city"],
              "additionalProperties": false
            }
          },
          "required": ["name"],
          "additionalProperties": false
        }
        """;

    [TestCase("""{ "name": "Ada" }""")]
    [TestCase("""{ "name": "Ada", "count": 10, "ratio": -0.5, "exact": false, "kind": "team", "tags": ["a", "b"], "filter": { "city": "Köln" } }""")]
    [TestCase("""{ "name": "Ada", "count": 3.0 }""")]
    [TestCase("""{ "name": "Ada", "count": null, "filter": null }""")]
    [TestCase("""{ "name": "😀😀😀😀😀" }""")]
    [TestCase("""{ "name": "日本", "unknown": null }""")]
    public void FittingArgumentsPass(string arguments)
    {
        Assert.That(() => Validate(arguments), Throws.Nothing);
    }

    [TestCase("""{}""", "Missing required argument 'name'.")]
    [TestCase("""{ "name": null }""", "Missing required argument 'name'.")]
    [TestCase("""{ "name": 5 }""", "Argument 'name' must be a string, but was 5.")]
    [TestCase("""{ "name": "A" }""", "Argument 'name' must be at least 2 characters long, but was \"A\", which has 1.")]
    [TestCase("""{ "name": "Adelheid" }""", "Argument 'name' must be at most 5 characters long, but was \"Adelheid\", which has 8.")]
    [TestCase("""{ "name": "Ada", "count": 11 }""", "Argument 'count' must be an integer from 1 to 10, but was 11. Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "count": 1.5 }""", "Argument 'count' must be an integer from 1 to 10, but was 1.5. Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "count": "3" }""", "Argument 'count' must be an integer from 1 to 10, but was \"3\". Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "ratio": "half" }""", "Argument 'ratio' must be a number, but was \"half\". Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "exact": "yes" }""", "Argument 'exact' must be true or false, but was \"yes\". Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "kind": "group" }""", "Argument 'kind' must be one of \"person\", \"team\", but was \"group\". Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "tags": "a" }""", "Argument 'tags' must be a list, but was \"a\". Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "tags": ["a", 2] }""", "Argument 'tags[1]' must be a string, but was 2. Leave it out if you do not need it.")]
    [TestCase("""{ "name": "Ada", "filter": {} }""", "Missing required argument 'filter.city'.")]
    [TestCase("""{ "name": "Ada", "filter": { "city": "Köln", "street": "Ring" } }""", "Argument 'filter' has no property 'street'. Its properties are: city.")]
    [TestCase("""{ "name": "Ada", "page": 2 }""", "The tool takes no argument 'page'. Its arguments are: name, count, ratio, exact, kind, tags, filter.")]
    [TestCase("""[ "Ada" ]""", "The arguments must be a JSON object, but were [ \"Ada\" ].")]
    public void ArgumentsWhichDoNotFitAreRefused(string arguments, string refusal)
    {
        Assert.That(() => Validate(arguments), Throws.ArgumentException.With.Message.EqualTo(refusal));
    }

    [Test]
    public void AToolWithoutArgumentsTakesNone()
    {
        using var schema = JsonDocument.Parse("""{ "type": "object", "properties": {}, "required": [], "additionalProperties": false }""");
        using var empty = JsonDocument.Parse("{}");
        using var extra = JsonDocument.Parse("""{ "query": "x" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => ToolArgumentSchemaValidator.Validate(empty.RootElement, schema.RootElement), Throws.Nothing);
            Assert.That(() => ToolArgumentSchemaValidator.Validate(default, schema.RootElement), Throws.Nothing, "A call without arguments has none to check.");
            Assert.That(() => ToolArgumentSchemaValidator.Validate(extra.RootElement, schema.RootElement), Throws.ArgumentException.With.Message.EqualTo("The tool takes no argument 'query'. Its arguments are: none."));
        }
    }

    [TestCase("""{ "description": "A name" }""", "The schema of argument 'name' names no type, so AI Studio cannot check it. The tool cannot be used.")]
    [TestCase("""{ "type": ["string", "null"] }""", "The schema of argument 'name' names the type [\"string\", \"null\"], which is not a single text, so AI Studio cannot check it. The tool cannot be used.")]
    [TestCase("""{ "type": "text" }""", "The schema of argument 'name' names the type 'text', which is none of object, array, string, number, integer, and boolean, so AI Studio cannot check it. The tool cannot be used.")]
    public void ASchemaOutsideTheSubsetRefusesTheCall(string nameSchema, string refusal)
    {
        using var schema = JsonDocument.Parse($$"""{ "type": "object", "properties": { "name": {{nameSchema}} } }""");
        using var arguments = JsonDocument.Parse("""{ "name": "Ada" }""");

        Assert.That(() => ToolArgumentSchemaValidator.Validate(arguments.RootElement, schema.RootElement), Throws.ArgumentException.With.Message.EqualTo(refusal));
    }

    [Test]
    public void ARequiredEntryWhichIsNoNameRefusesTheCall()
    {
        using var schema = JsonDocument.Parse("""{ "type": "object", "properties": { "name": { "type": "string" } }, "required": [1] }""");
        using var arguments = JsonDocument.Parse("""{ "name": "Ada" }""");

        Assert.That(() => ToolArgumentSchemaValidator.Validate(arguments.RootElement, schema.RootElement), Throws.ArgumentException.With.Message.EqualTo("The schema of the arguments lists 1 as a required property, which is not a name, so AI Studio cannot check them. The tool cannot be used."));
    }

    private static void Validate(string arguments)
    {
        using var schema = JsonDocument.Parse(SCHEMA);
        using var document = JsonDocument.Parse(arguments);
        ToolArgumentSchemaValidator.Validate(document.RootElement, schema.RootElement);
    }
}