using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks how a table with formulas travels to the runtime, and how the answer comes back.
/// </summary>
/// <remarks>
/// Both are spelled out in the wire format of the runtime, as its own test
/// answers_in_the_form_the_app_expects spells them out in runtime/src/spreadsheet_formulas/tests.rs.
/// </remarks>
[TestFixture]
public sealed class TableFormulasTests
{
    [Test]
    public void ATableIsSentAsExcelWouldHoldIt()
    {
        var table = new TableData(
            [new("Größe 日本", TableColumnType.TEXT), new(string.Empty, TableColumnType.NUMBER), new("Tag", TableColumnType.DATE), new("Ja", TableColumnType.BOOLEAN), new("Urteil", TableColumnType.FORMULA)],
            [["=A1\r\nb", "-1.5E-3", "2026-12-25", "true", "=IF(D2,\"a\r\nb\",1)"], ["", "=B2*Satz", "=C2+1", "false", ""]])
        {
            Inputs = [new("Satz", TableColumnType.NUMBER, "0.035")],
        };

        var json = JsonSerializer.SerializeToNode(TableFormulas.CreateRequest(table, usesDecimalComma: true), RustService.JSON_OPTIONS);

        var expected = JsonNode.Parse("""
            {
              "rows": [
                [{ "kind": "Text", "text": "Größe 日本" }, { "kind": "Empty" }, { "kind": "Text", "text": "Tag" }, { "kind": "Text", "text": "Ja" }, { "kind": "Text", "text": "Urteil" }],
                [{ "kind": "Text", "text": "=A1\nb" }, { "kind": "Number", "number": -0.0015 }, { "kind": "Number", "number": 46381 }, { "kind": "Boolean", "boolean": true }, { "kind": "Formula", "text": "=IF(D2,\"a\nb\",1)" }],
                [{ "kind": "Empty" }, { "kind": "Formula", "text": "=B2*Satz" }, { "kind": "Formula", "text": "=C2+1" }, { "kind": "Boolean", "boolean": false }, { "kind": "Empty" }]
              ],
              "inputs": [{ "name": "Satz", "value": { "kind": "Number", "number": 0.035 } }],
              "uses_decimal_comma": true
            }
            """);
        Assert.That(JsonNode.DeepEquals(json, expected), Is.True, json!.ToJsonString());
    }

    [Test]
    public async Task TheResultsComeBackWithTheirKinds()
    {
        var response = await ComputeAsync(HttpStatusCode.OK, """
            {
              "success": true,
              "message": "",
              "issues": [],
              "results": [
                { "cell": { "row": 2, "column": 2 }, "formula": "A2*Satz", "value": { "kind": "Number", "number": 5.0 } },
                { "cell": { "row": 2, "column": 28 }, "formula": "\"\"", "value": { "kind": "Text", "text": "" } },
                { "cell": { "row": 3, "column": 3 }, "formula": "NOT(A3)", "value": { "kind": "Boolean", "boolean": false } }
              ],
              "input_names": ["Satz"]
            }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Success, Is.True);
            Assert.That(response.Results.Select(result => result.Cell.Name), Is.EqualTo(new[] { "B2", "AB2", "C3" }));
            Assert.That(response.Results.Select(result => result.Value), Is.EqualTo(new SpreadsheetCell[] { new(SpreadsheetCellKind.NUMBER, Number: 5), new(SpreadsheetCellKind.TEXT, Text: string.Empty), new(SpreadsheetCellKind.BOOLEAN, Boolean: false) }));
            Assert.That(response.Results.Select(result => result.Value.IsValue), Is.All.True, "An empty text is a result, too.");
            Assert.That(response.InputNames, Is.EqualTo(new[] { "Satz" }));
        }
    }

    [Test]
    public async Task TheIssuesComeBackWithTheirCells()
    {
        var response = await ComputeAsync(HttpStatusCode.OK, """
            {
              "success": true,
              "message": "",
              "issues": [
                { "code": "SYNTAX_ERROR", "cell": { "row": 7, "column": 3 }, "subject": "(", "character": 5, "related_cells": [] },
                { "code": "TOO_MUCH_WORK", "cell": null, "subject": "", "character": null, "related_cells": [{ "row": 2, "column": 1 }] },
                { "code": "SOMETHING_NEW", "cell": null, "subject": "", "character": null, "related_cells": [] }
              ],
              "results": [],
              "input_names": []
            }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Issues.Select(issue => issue.Code), Is.EqualTo(new[] { FormulaIssueCode.SYNTAX_ERROR, FormulaIssueCode.TOO_MUCH_WORK, FormulaIssueCode.UNKNOWN }));
            Assert.That(response.Issues[0].Cell?.Name, Is.EqualTo("C7"));
            Assert.That(response.Issues[0].Character, Is.EqualTo(5));
            Assert.That(response.Issues[1].Cell, Is.Null);
            Assert.That(response.Issues[1].RelatedCells.Single().Name, Is.EqualTo("A2"));
        }
    }

    [TestCase(HttpStatusCode.InternalServerError, "")]
    [TestCase(HttpStatusCode.OK, "null")]
    [TestCase(HttpStatusCode.OK, "no JSON")]
    [TestCase(HttpStatusCode.OK, """{"success":false,"message":"The computation panicked","issues":[],"results":[],"input_names":[]}""")]
    public async Task AFailureNeverLooksLikeATableWithoutResults(HttpStatusCode status, string answer)
    {
        var response = await ComputeAsync(status, answer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Is.Not.Empty);
        }
    }

    private static async Task<ComputeFormulasResponse> ComputeAsync(HttpStatusCode status, string answer)
    {
        using var runtime = new AnsweringRuntime(status, answer);
        using var service = new RustService(runtime);
        return await service.ComputeFormulasAsync(new([], [], UsesDecimalComma: false));
    }

    private sealed class AnsweringRuntime(HttpStatusCode status, string answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(
            request.RequestUri!.AbsolutePath is "/spreadsheet/formulas/compute"
                ? new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}