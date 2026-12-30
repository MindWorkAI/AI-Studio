using System.Text.Json;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what the model reads about a singular value decomposition, a condition number, and a least squares problem.
/// </summary>
[TestFixture]
public sealed class NumericalDecompositionToolTests : NumericalToolTestBase
{
    private const string MATRIX = """[["4","0"],["0","2"],["0","0"]]""";

    private const string LINE = """[["1","0"],["1","1"],["1","2"]]""";

    /// <summary>
    /// The decomposition of the matrix above.
    /// </summary>
    private const string DECOMPOSITION = """
                                         {"success":true,"message":"","failure":"NONE","singular_values":{"values":[4,2],"error":1e-15,"rank":2,"groups":[],"condition":{"value":2,"error":1e-15},
                                         "left":{"rows":3,"columns":2,"real":[1,0,0,1,0,0],"imaginary":null},"right":{"rows":2,"columns":2,"real":[1,0,0,1],"imaginary":null},"vector_errors":[1e-15,1e-15]} }
                                         """;

    [Test]
    public async Task ASmallMatrixIsDecomposedNumericallyAsWell()
    {
        this.Runtime.ComputedMatrix = DECOMPOSITION;
        var result = await this.RunAsync("svd", MATRIX);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.StartWith("""{"operation":"SingularValues","matrix":{"rows":3,"columns":2,"real":[4,0,0,2,0,0],""").And.EndsWith(""""with_vectors":true}""""));
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "row_count", "column_count", "approximate", "rank", "singular_values", "left_singular_vectors", "right_singular_vectors", "verification" }));
            Assert.That(result["singular_values"]!["decimals"]!.ToJsonString(), Is.EqualTo("""["4.00000000000000","2.00000000000000"]"""));
            Assert.That(result["left_singular_vectors"]!["decimals"]!.ToJsonString(), Is.EqualTo("""[["1.00000000000000","0"],["0","1.00000000000000"],["0","0"]]"""));
            Assert.That(result["left_singular_vectors"]!["row_count"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(result["right_singular_vectors"]!["row_count"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(result["rank"]!.GetValue<int>(), Is.EqualTo(2));
        }
    }

    [Test]
    public async Task EachLargePartOfADecompositionHasItsOwnId()
    {
        const int ROWS = 40;
        var left = string.Join(',', Enumerable.Range(0, ROWS * 2).Select(position => position is 0 or 3 ? 1 : 0));
        this.Runtime.ComputedMatrix = $$"""
                                        {"success":true,"message":"","failure":"NONE","singular_values":{"values":[4,2],"error":1e-15,"rank":2,"groups":[],"condition":{"value":2,"error":1e-15},
                                        "left":{"rows":{{ROWS}},"columns":2,"real":[{{left}}],"imaginary":null},"right":{"rows":2,"columns":2,"real":[1,0,0,1],"imaginary":null},"vector_errors":[1e-15,1e-15]} }
                                        """;
        var result = await this.RunAsync("svd", $"[{string.Join(',', Enumerable.Repeat("""["1.5","2"]""", ROWS))}]");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["singular_values"]!.AsObject().ContainsKey("stored_result"), Is.False);
            Assert.That(result["left_singular_vectors"]!["stored_result"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(result["right_singular_vectors"]!.AsObject().ContainsKey("stored_result"), Is.False);
            Assert.That(this.Place.Results.Select(stored => (stored.Name, stored.Operation, stored.Kind, stored.RowCount, stored.ColumnCount)), Is.EqualTo(new[] { ("left_singular_vectors", "svd", CalculationResultKind.MATRIX, ROWS, 2) }));
        }
    }

    [Test]
    public async Task WhatADecompositionLeavesOpenIsSaid()
    {
        this.Runtime.ComputedMatrix = """
                                      {"success":true,"message":"","failure":"NONE","singular_values":{"values":[3,3,1,1e-17],"error":1e-15,"rank":3,"groups":[[0,1]],"condition":{"value":1e15,"error":null},
                                      "left":{"rows":4,"columns":4,"real":[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1],"imaginary":null},"right":{"rows":4,"columns":4,"real":[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1],"imaginary":null},"vector_errors":[null,null,1e-15,0.7]} }
                                      """;
        var result = await this.RunAsync("svd", Diagonal(4, "1"));

        Assert.That(Issues(result), Is.EqualTo(new[]
        {
            "Not even the first digit of singular value 4 is certain, so it stands as 0. The true value may be 0, or as small as the error.",
            "The rank counts the singular values which are larger than their error, so the true rank may be higher.",
            "Some singular values differ by no more than their errors: 1, 2. The singular vectors of such a group are not certain one by one. Only the space which they span together is.",
            "No digit is certain in the singular vectors of singular value 4: changing the entries of the matrix as little as rounding does leads to others.",
        }));
    }

    [TestCase("""{"value":15257575.4,"error":0.04}""", "[4,2.6e-7]", 2, """{"decimal":"15257575.4","error":"0.09"}""")]
    [TestCase("""{"value":4e15,"error":null}""", "[4,1e-17]", 1, """{"at_least":"3.8e+15"}""")]
    [TestCase("""{"value":4e15,"error":9e15}""", "[4,1.2e-15]", 2, """{"at_least":"1.8e+15"}""")]
    [TestCase("null", "[0,0]", 0, null)]
    public async Task AConditionNumberIsAsCertainAsTheSmallestSingularValue(string condition, string values, int rank, string? expected)
    {
        this.Runtime.ComputedMatrix = $$"""{"success":true,"message":"","failure":"NONE","singular_values":{"values":{{values}},"error":1e-15,"rank":{{rank}},"groups":[],"condition":{{condition}},"left":null,"right":null,"vector_errors":[null,null]} }""";
        var result = await this.RunAsync("condition_number", MATRIX);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.EndWith(""""with_vectors":false}""""));
            Assert.That(result["condition_number"]?.ToJsonString(), Is.EqualTo(expected).Using<string?, string?>((actual, wanted) => actual == wanted?.Replace("+", "\\u002B")));
            Assert.That(result["rank"]!.GetValue<int>(), Is.EqualTo(rank));
            Assert.That(Issues(result), Has.Length.EqualTo(rank < 2 ? 2 : expected!.Contains("at_least") ? 1 : 0));
        }
    }

    [Test]
    public async Task ALineIsFittedToData()
    {
        this.Runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","least_squares":{"rank":2,"solution":{"values":[1.0833333333333333,1.95],"errors":[2e-15,1e-15],"residual":0.2041241452319315,"residual_error":3e-15} } }""";
        var result = await this.RunAsync("least_squares", LINE, """[["1.1","3","5"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain("""right_side":{"rows":3,"columns":1,"real":[1.1,3,5],"""));
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "row_count", "column_count", "approximate", "solutions", "residual", "unknowns", "verification" }));
            Assert.That(result["solutions"]!.GetValue<string>(), Is.EqualTo("one"));
            Assert.That(result["unknowns"]!["decimals"]!.ToJsonString(), Is.EqualTo("""["1.08333333333333","1.95000000000000"]"""));
            Assert.That(result["residual"]!["decimal"]!.GetValue<string>(), Is.EqualTo("0.20412414523193"));
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    [Test]
    public async Task DataWhichDoesNotDecideHasNoUnknowns()
    {
        this.Runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","least_squares":{"rank":1,"solution":null} }""";
        var result = await this.RunAsync("least_squares", """[["1","2"],["1","2"],["1","2"]]""", """[["1","3","5"]]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["solutions"]!.GetValue<string>(), Is.EqualTo("infinitely_many"));
            Assert.That(result.ContainsKey("unknowns"), Is.False);
            Assert.That(Issues(result), Is.EqualTo(new[] { "As far as floating-point numbers can tell, the matrix has the rank 1, but 2 columns. So infinitely many solutions come equally close, and there are no unknowns." }));
        }
    }

    [Test]
    public async Task TheRightSideMayBeLongerThanAnyOtherVector()
    {
        this.Runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","least_squares":{"rank":1,"solution":{"values":[2],"errors":[1e-13],"residual":0,"residual_error":1e-12} } }""";
        var rows = string.Join(',', Enumerable.Repeat("""["1"]""", 2_000));
        var rightSide = string.Join(',', Enumerable.Repeat("\"2\"", 2_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.RunAsync("least_squares", $"[{rows}]", $"[[{rightSide}]]"))["unknowns"]!["decimals"]![0]!.GetValue<string>(), Is.EqualTo("2.000000000000"));
            Assert.That(() => this.RunAsync("least_squares", $"[{rows}]", """[["1","2"]]"""), Throws.ArgumentException.With.Message.EqualTo("The operation 'least_squares' takes a vector with one entry for each row of the matrix, but the matrix has 2000 rows and 1 columns, and the vector has 2 entries."));
            Assert.That(() => this.RunAsync("least_squares", $"[{rows}]"), Throws.ArgumentException.With.Message.EqualTo("The operation 'least_squares' takes exactly one vector, but argument 'vectors' has 0."));
        }
    }

    [TestCase("svd", """[["1","x"]]""", "[]", "Argument 'matrix, row 1, column 2' is 'x', but the operation 'svd' takes numbers only.")]
    [TestCase("condition_number", """[["1"],["2*i"]]""", "[]", "Argument 'matrix, row 2, column 1' is '2*i', but the operation 'condition_number' takes real numbers only.")]
    [TestCase("least_squares", """[["1"],["2"]]""", """[["1","i"]]""", "Argument 'vectors, entry 2 of vector 1' is 'i', but the operation 'least_squares' takes real numbers only.")]
    public async Task OnlyRealNumbersAreTaken(string operation, string matrix, string vectors, string expected)
    {
        Assert.That(await this.RefusalAsync(operation, matrix, vectors), Is.EqualTo(expected));
        Assert.That(this.Runtime.ComputedMatrices, Is.Empty);
    }

    [TestCase("svd", "[]", "The AI wants to calculate the singular value decomposition of a matrix with [25] rows and [2] columns, whose first row is '[1.5, 2]'.")]
    [TestCase("condition_number", "[]", "The AI wants to calculate the condition number of a matrix with [25] rows and [2] columns, whose first row is '[1.5, 2]', i.e., how strongly errors in its entries can grow.")]
    [TestCase("least_squares", null, "The AI wants to solve [25] linear equations with [2] unknowns as closely as possible, using the method of least squares. The first equation has the coefficients '[1.5, 2]' and the right side '[7]'.")]
    public async Task TheConfirmationShowsTheSizeOfALargeMatrix(string operation, string? vectors, string expected)
    {
        var matrix = $"[{string.Join(',', Enumerable.Repeat("""["1.5","2"]""", 25))}]";
        vectors ??= JsonSerializer.Serialize(new[] { Enumerable.Repeat("7", 25) });
        var description = await this.Tool.DescribeCallAsync(DescribedToolCall.Arguments(Json(operation, matrix, vectors)), DescribedToolCall.Context(calculationResults: this.Place.Store));

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo(expected));
    }
}