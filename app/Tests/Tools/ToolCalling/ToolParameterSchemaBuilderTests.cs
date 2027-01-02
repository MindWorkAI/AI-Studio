using System.Text.Json.Nodes;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the plain JSON Schema a tool describes its arguments with.
/// </summary>
/// <remarks>
/// This is the form Anthropic and every host without strict mode receive as written, so it has to
/// mean exactly what the tool expects. The translation for strict mode is checked on its own, see
/// OpenAIStrictToolSchemaTests.
/// </remarks>
[TestFixture]
public sealed class ToolParameterSchemaBuilderTests
{
    [Test]
    public void AListOfChoicesRestrictsEveryEntry()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().OptionalStringArray("data_source_ids", "The data sources.", "first", "second"));
        var property = schema["properties"]!["data_source_ids"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(property["type"]!.GetValue<string>(), Is.EqualTo("array"));
            Assert.That(property["description"]!.GetValue<string>(), Is.EqualTo("The data sources."));
            Assert.That(property["items"]!["type"]!.GetValue<string>(), Is.EqualTo("string"));
            Assert.That(property["items"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>()), Is.EqualTo(new[] { "first", "second" }));
        }
    }

    [Test]
    public void AnOptionalBooleanIsABooleanWhichMayBeLeftOut()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().OptionalBoolean("is_unread", "Unread mails only."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["is_unread"]!["type"]!.GetValue<string>(), Is.EqualTo("boolean"));
            Assert.That(schema["required"]!.AsArray(), Is.Empty);
        }
    }

    [Test]
    public void ARequiredBooleanIsRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().RequiredBoolean("is_unread", "Unread mails only."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["is_unread"]!["type"]!.GetValue<string>(), Is.EqualTo("boolean"));
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "is_unread" }));
        }
    }

    [Test]
    public void AListWithoutChoicesTakesAnyString()
    {
        var items = Built(ToolParameterSchemaBuilder.Create().OptionalStringArray("tags", "Some tags."))["properties"]!["tags"]!["items"]!;

        Assert.That(items["enum"], Is.Null, "An empty enum would allow no entry at all rather than any.");
    }

    [Test]
    public void AnOptionalListIsNotRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create()
            .RequiredString("query", "The search query.")
            .OptionalStringArray("data_source_ids", "The data sources.", "first"));

        Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "query" }));
    }

    [Test]
    public void ARequiredListOfNumbersIsRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().RequiredNumberArray("data", "The values."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["data"]!["type"]!.GetValue<string>(), Is.EqualTo("array"));
            Assert.That(schema["properties"]!["data"]!["items"]!["type"]!.GetValue<string>(), Is.EqualTo("number"));
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "data" }));
        }
    }

    [Test]
    public void AnOptionalListOfWholeNumbersIsNotRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().OptionalIntegerArray("repetitions", "How often."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["repetitions"]!["type"]!.GetValue<string>(), Is.EqualTo("array"));
            Assert.That(schema["properties"]!["repetitions"]!["items"]!["type"]!.GetValue<string>(), Is.EqualTo("integer"));
            Assert.That(schema["required"]?.AsArray() ?? [], Is.Empty);
        }
    }

    [Test]
    public void ARequiredNumberAndAListOfWholeNumbersAreRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().RequiredNumber("amount", "How much.").RequiredIntegerArray("numbers", "Which ones."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["amount"]!["type"]!.GetValue<string>(), Is.EqualTo("number"));
            Assert.That(schema["properties"]!["numbers"]!["type"]!.GetValue<string>(), Is.EqualTo("array"));
            Assert.That(schema["properties"]!["numbers"]!["items"]!["type"]!.GetValue<string>(), Is.EqualTo("integer"));
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "amount", "numbers" }));
        }
    }

    [Test]
    public void ARequiredListTakesAnyStringAndIsRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create()
            .RequiredString("path", "The file.")
            .RequiredStringArray("phrases", "The phrases."));

        var property = schema["properties"]!["phrases"]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(property["type"]!.GetValue<string>(), Is.EqualTo("array"));
            Assert.That(property["description"]!.GetValue<string>(), Is.EqualTo("The phrases."));
            Assert.That(property["items"]!.ToJsonString(), Is.EqualTo("""{"type":"string"}"""));
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "path", "phrases" }));
        }
    }

    [Test]
    public void AListOfListsTakesAnyStringsAndMayBeRequired()
    {
        var schema = Built(ToolParameterSchemaBuilder.Create().RequiredStringLists("rows", "The rows.").OptionalStringLists("matrix", "The matrix."));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["rows"]!.ToJsonString(), Is.EqualTo("""{"type":"array","description":"The rows.","items":{"type":"array","items":{"type":"string"}}}"""));
            Assert.That(schema["properties"]!["matrix"]!.ToJsonString(), Is.EqualTo("""{"type":"array","description":"The matrix.","items":{"type":"array","items":{"type":"string"}}}"""));
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "rows" }));
        }
    }

    [Test]
    public void AListOfObjectsDescribesTheirPropertiesAtEveryDepth()
    {
        var entry = NamedArgumentValue.EntrySchema("The name.", "The value.");
        var schema = Built(ToolParameterSchemaBuilder.Create()
            .RequiredObjectArray("placeholders", "The placeholders.", entry)
            .OptionalObjectArray("rows", "The rows.", NamedArgumentValue.GroupSchema("The placeholders of a row.", entry)));

        const string ENTRY = """{"type":"object","properties":{"name":{"type":"string","description":"The name."},"value":{"type":"string","description":"The value."}},"required":["name","value"],"additionalProperties":false}""";
        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!["placeholders"]!.ToJsonString(), Is.EqualTo($$$"""{"type":"array","description":"The placeholders.","items":{{{ENTRY}}}}"""));
            Assert.That(schema["properties"]!["rows"]!.ToJsonString(), Is.EqualTo($$$"""{"type":"array","description":"The rows.","items":{"type":"object","properties":{"values":{"type":"array","description":"The placeholders of a row.","items":{{{ENTRY}}}}},"required":["values"],"additionalProperties":false}}"""));
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EqualTo(new[] { "placeholders" }));
        }
    }

    [Test]
    public void AnEntryOfAListLeavesNoPropertyOut() => Assert.That(() => ToolParameterSchemaBuilder.Create().OptionalObjectArray("rows", "The rows.", ToolParameterSchemaBuilder.Create().OptionalString("note", "A note.")), Throws.ArgumentException, "The strict mode of OpenAI refuses an optional property within an entry.");

    private static JsonNode Built(ToolParameterSchemaBuilder builder) => JsonNode.Parse(builder.Build().GetRawText())!;
}