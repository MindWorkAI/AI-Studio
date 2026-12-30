using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks linear_algebra from the arguments of a model to the result it reads. VectorAlgebraTests cover the computations.
/// </summary>
[TestFixture]
public sealed class LinearAlgebraToolTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static readonly LinearAlgebraTool TOOL = new(SERVICE, null!, null!, NullLogger<LinearAlgebraTool>.Instance);

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static Task<ToolExecutionResult> Run(string json, CalculationResultStore? store = null) => TOOL.ExecuteAsync(Arguments(json), new ToolExecutionContext
    {
        Definition = TOOL.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        SettingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!),
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        ToolCallId = "call-1",
        CalculationResults = store,
    });

    private static async Task<JsonObject> Execute(string json) => (JsonObject)(await Run(json)).JsonContent!;

    private static string Text(JsonObject json, string property) => json[property]!.GetValue<string>();

    private static IEnumerable<string> Texts(JsonObject json, string property) => json[property]?.AsArray().Select(value => value!.GetValue<string>()) ?? [];

    private static string RequestRefusal(string json) => Assert.Throws<ArgumentException>(() => LinearAlgebraArguments.Read(Arguments(json)))!.Message;

    private static async Task<string> Refusal(string json) => (await Assert.ThrowsAsync<MathComputationException>(() => Execute(json)))!.Message;

    private static string Entries(int count, string entry = "\"1\"") => $"[{string.Join(',', Enumerable.Repeat(entry, count))}]";

    [Test]
    public async Task GivesTheAngleBetweenTwoVectors()
    {
        var result = await Execute("""{"operation": "angle", "vectors": [["1", "2", "3"], [4, 5, 6]], "coefficients": null, "norm_type": null}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "vectors", "result", "result_latex", "decimal", "digits", "degrees", "verification" }));
            Assert.That(Text(result, "operation"), Is.EqualTo("angle"));
            Assert.That(Texts(result, "vectors"), Is.EqualTo(new[] { "[1, 2, 3]", "[4, 5, 6]" }));
            Assert.That(Text(result, "result"), Is.EqualTo("arccos(16/77 * sqrt(22))"));
            Assert.That(Text(result, "decimal"), Is.EqualTo("0.225726128552734"));
            Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(Text(result, "degrees"), Is.EqualTo("12.9331544918991"));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    [Test]
    public async Task GivesARightAngleInExactDegrees()
    {
        var result = await Execute("""{"operation": "angle", "vectors": [["1", "0"], ["0", "2"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo("pi / 2"));
            Assert.That(Text(result, "degrees_exact"), Is.EqualTo("90"));
        }
    }

    [Test]
    public async Task NormalizesAVectorWithADecimalForEachEntry()
    {
        var result = await Execute("""{"operation": "normalize", "vectors": [["1", "2", "3"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Does.StartWith("[").And.Contain("sqrt(14)"));
            Assert.That(Text(result, "result_latex"), Does.Contain(@"\begin{bmatrix}").And.Contain(@"\sqrt{14}"));
            Assert.That(Texts(result, "decimals"), Is.EqualTo(new[] { "0.267261241912424", "0.534522483824849", "0.801783725737273" }));
            Assert.That(result.ContainsKey("decimal"), Is.False);
        }
    }

    [Test]
    public async Task GivesACrossProductOfVariablesWithoutDecimals()
    {
        var result = await Execute("""{"operation": "cross", "vectors": [["a", "b", "c"], ["x", "y", "z"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo("[b * z - c * y, c * x - a * z, a * y - b * x]"));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(result.ContainsKey("decimals"), Is.False);
            Assert.That(result.ContainsKey("digits"), Is.False);
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    [Test]
    public async Task GivesACrossProductWithRoots()
    {
        var result = await Execute("""{"operation": "cross", "vectors": [["sqrt(2)", "0", "1"], ["0", "sqrt(3)", "x"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo("[-sqrt(3), -sqrt(2) * x, sqrt(6)]"));
            Assert.That(Text(result, "result_latex"), Is.EqualTo(@"\begin{bmatrix}-\sqrt{3} \\ -\sqrt{2} \cdot x \\ \sqrt{6}\end{bmatrix}"));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"), "No proof covers roots, so the right angles are checked with numbers.");
        }
    }

    [TestCase("""{"operation": "add_vectors", "vectors": [["1", "1", "0"], ["1/3", 0.1, "2"], ["1", "1", "1"]]}""", "[7/3, 21/10, 3]")]
    [TestCase("""{"operation": "subtract_vectors", "vectors": [["5", "1"], ["3", "4"]]}""", "[2, -3]")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["2", "-4"]], "coefficients": ["1/2"]}""", "[1, -2]")]
    [TestCase("""{"operation": "linear_combination", "vectors": [["1", "0"], ["1", "1"]], "coefficients": ["2", "-1"]}""", "[1, -1]")]
    [TestCase("""{"operation": "dot", "vectors": [["1", "2", "3"], ["4", "5", "6"]]}""", "32")]
    [TestCase("""{"operation": "norm", "vectors": [["3", "-4"]]}""", "5")]
    [TestCase("""{"operation": "norm", "vectors": [["3", "-4"]], "norm_type": "manhattan"}""", "7")]
    [TestCase("""{"operation": "norm", "vectors": [["3", "-4"]], "norm_type": "maximum"}""", "4")]
    [TestCase("""{"operation": "distance", "vectors": [["1", "1"], ["4", "5"]]}""", "5")]
    [TestCase("""{"operation": "distance", "vectors": [["1", "1"], ["4", "5"]], "norm_type": "manhattan"}""", "7")]
    [TestCase("""{"operation": "project", "vectors": [["2", "3"], ["4", "0"]]}""", "[2, 0]")]
    public async Task EveryOperationTakesTheVectorsInTheirOrder(string arguments, string expected)
    {
        var result = await Execute(arguments);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task ShowsTheCoefficientsAndTheNormItUsed()
    {
        var scaled = await Execute("""{"operation": "scale_vector", "vectors": [["x", "1"]], "coefficients": [2]}""");
        var length = await Execute("""{"operation": "norm", "vectors": [["1", "1"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(scaled, "coefficients"), Is.EqualTo(new[] { "2" }));
            Assert.That(scaled.ContainsKey("norm_type"), Is.False);
            Assert.That(Text(length, "norm_type"), Is.EqualTo("euclidean"));
            Assert.That(length.ContainsKey("coefficients"), Is.False);
        }
    }

    [Test]
    public async Task SaysWhereAResultHoldsAndWhatTheVariablesStandFor()
    {
        var result = await Execute("""{"operation": "normalize", "vectors": [["a", "b"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "condition"), Is.EqualTo("not (a = 0 and b = 0)"));
            Assert.That(Texts(result, "issues"), Does.Contain("The variables stand for real numbers."));
        }
    }

    [TestCase("add_vectors", "[2 + i, 0]")]
    [TestCase("subtract_vectors", "[i, 2]")]
    public async Task ComplexEntriesAreTakenWhereNoLengthMatters(string operation, string expected)
    {
        var result = await Execute($$"""{"operation": "{{operation}}", "vectors": [["1 + i", "1"], ["1", "-1"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved").Or.EqualTo("passed"));
        }
    }

    [TestCase("dot")]
    [TestCase("distance")]
    [TestCase("angle")]
    [TestCase("project")]
    public async Task ComplexEntriesAreRefusedWhereALengthMatters(string operation)
    {
        Assert.That(await Refusal($$"""{"operation": "{{operation}}", "vectors": [["1", "2"], ["x", "2*i"]]}"""), Is.EqualTo($"Entry 2 of vector 2 is '2 * i', which is not real, but the operation '{operation}' takes real numbers only. For complex ones, a dot product is defined in two ways, with and without conjugation, and lengths, distances, angles, and projections depend on it."));
    }

    [TestCase("norm")]
    [TestCase("normalize")]
    public async Task ComplexEntriesOfASingleVectorAreRefusedAsWell(string operation)
    {
        Assert.That(await Refusal($$"""{"operation": "{{operation}}", "vectors": [["sqrt(-2) * x", "2"]]}"""), Does.StartWith("Entry 1 of vector 1 is ").And.Contain($"the operation '{operation}' takes real numbers only"));
    }

    [Test]
    public async Task TellsATinyImaginaryPartFromRounding()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Refusal("""{"operation": "dot", "vectors": [["sqrt(2) + i/10^30", "1"], ["1", "1"]]}"""), Does.StartWith("Entry 1 of vector 1 is ").And.Contain("which is not real"));
            Assert.That(await Refusal("""{"operation": "norm", "vectors": [["1", "1 + i/10^30"]]}"""), Does.StartWith("Entry 2 of vector 1 is ").And.Contain("which is not real"));
            Assert.That(Text(await Execute("""{"operation": "dot", "vectors": [["e^(i*pi) + 1", "2"], ["1", "3"]]}"""), "result"), Is.EqualTo("6"));
        }
    }

    [TestCase("""{"operation": "add_vectors", "vectors": [["1", "2"], ["3", "2x"]]}""", "Argument 'vectors, entry 2 of vector 2' ")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["1"]], "coefficients": ["x = 1"]}""", "Argument 'coefficients, entry 1' ")]
    [TestCase("""{"operation": "norm", "vectors": [["1", ""]]}""", "Argument 'vectors, entry 2 of vector 1' is empty.")]
    public async Task ARefusalNamesTheEntry(string arguments, string expected)
    {
        Assert.That(await Refusal(arguments), Does.StartWith(expected));
    }

    [TestCase("""{"operation": "add", "vectors": [["1"]]}""", "Argument 'operation' must be one of add_vectors, subtract_vectors, scale_vector, linear_combination, dot, cross, norm, normalize, distance, angle, project, add_matrices, subtract_matrices, scale_matrix, multiply_matrices, multiply_matrix_by_vector, transpose, trace, power, determinant, inverse, rref, rank, null_space, solve_linear_system, characteristic_polynomial, eigenvalues, eigenvectors, svd, condition_number, least_squares, but was \"add\".")]
    [TestCase("""{"operation": "norm"}""", "Missing required argument 'vectors'.")]
    [TestCase("""{"operation": "norm", "vectors": []}""", "The operation 'norm' takes exactly one vector, but argument 'vectors' has 0.")]
    [TestCase("""{"operation": "norm", "vectors": [["1"], ["2"]]}""", "The operation 'norm' takes exactly one vector, but argument 'vectors' has 2.")]
    [TestCase("""{"operation": "add_vectors", "vectors": [["1"]]}""", "The operation 'add_vectors' takes at least two vectors, but argument 'vectors' has 1.")]
    [TestCase("""{"operation": "linear_combination", "vectors": [], "coefficients": ["1"]}""", "The operation 'linear_combination' takes at least one vector, but argument 'vectors' has 0.")]
    [TestCase("""{"operation": "linear_combination", "vectors": [["1"]], "coefficients": []}""", "Argument 'coefficients' is required for the operation 'linear_combination': it names the numbers the vectors are multiplied by.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], ["1"], ["1"]]}""", "The operation 'dot' takes exactly two vectors, but argument 'vectors' has 3.")]
    [TestCase("""{"operation": "dot", "vectors": [["1", "2"], ["1"]]}""", "All vectors must have the same number of entries, but vector 1 has 2 and vector 2 has 1.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], []]}""", "Vector 2 has no entries.")]
    [TestCase("""{"operation": "cross", "vectors": [["1", "2"], ["3", "4"]]}""", "A cross product takes vectors with exactly 3 entries, but vector 1 has 2.")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["1"]]}""", "Argument 'coefficients' is required for the operation 'scale_vector': it names the numbers the vectors are multiplied by.")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["1"]], "coefficients": ["1", "2"]}""", "The operation 'scale_vector' takes one coefficient for each vector, but argument 'coefficients' has 2 and argument 'vectors' has 1.")]
    [TestCase("""{"operation": "linear_combination", "vectors": [["1"], ["2"]], "coefficients": ["1"]}""", "The operation 'linear_combination' takes one coefficient for each vector, but argument 'coefficients' has 1 and argument 'vectors' has 2.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], ["2"]], "coefficients": ["1"]}""", "Argument 'coefficients' is not used by the operation 'dot'. Leave it out.")]
    [TestCase("""{"operation": "normalize", "vectors": [["1"]], "norm_type": "maximum"}""", "Argument 'norm_type' is not used by the operation 'normalize'. Leave it out.")]
    [TestCase("""{"operation": "norm", "vectors": [["1"]], "norm_type": "l2"}""", "Argument 'norm_type' must be one of euclidean, manhattan, maximum, but was \"l2\". Leave it out for the usual length, and for any operation but norm and distance.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], ["2"]], "matrix": [["1"]]}""", "Argument 'matrix' is not used by the operation 'dot'. Leave it out.")]
    public void RefusesVectorsWhichDoNotFitTheOperation(string arguments, string expected)
    {
        Assert.That(RequestRefusal(arguments), Is.EqualTo(expected));
    }

    [TestCase("""{"operation": "add_matrices", "vectors": [], "matrix": [["1", "2"], ["3", "4"]], "second_matrix": [["5", "6"], ["7", "8"]]}""", "[[6, 8], [10, 12]]")]
    [TestCase("""{"operation": "subtract_matrices", "vectors": [], "matrix": [["1", "2"], ["3", "4"]], "second_matrix": [["5", "7"], ["7", "8"]]}""", "[[-4, -5], [-4, -4]]")]
    [TestCase("""{"operation": "scale_matrix", "vectors": [], "matrix": [["1", "2"], ["3", "4"]], "coefficients": ["1/2"]}""", "[[1/2, 1], [3/2, 2]]")]
    [TestCase("""{"operation": "multiply_matrices", "vectors": [], "matrix": [["1", "2"], ["3", "4"]], "second_matrix": [["5", "6"], ["7", "8"]]}""", "[[19, 22], [43, 50]]")]
    [TestCase("""{"operation": "multiply_matrix_by_vector", "vectors": [["5", "6"]], "matrix": [["1", "2"], ["3", "4"], ["0", "1"]]}""", "[17, 39, 6]")]
    [TestCase("""{"operation": "transpose", "vectors": [], "matrix": [[1, 2, 3], [4, 5, "x"]]}""", "[[1, 4], [2, 5], [3, x]]")]
    [TestCase("""{"operation": "trace", "vectors": [], "matrix": [["1", "2"], ["3", "4"]]}""", "5")]
    [TestCase("""{"operation": "power", "vectors": [], "matrix": [["1", "1"], ["1", "0"]], "exponent": 10}""", "[[89, 55], [55, 34]]")]
    [TestCase("""{"operation": "power", "vectors": [], "matrix": [["2", "1"], ["1", "1"]], "exponent": -1}""", "[[1, -1], [-1, 2]]")]
    [TestCase("""{"operation": "power", "vectors": [], "matrix": [["2", "1"], ["1", "1"]], "exponent": 0}""", "[[1, 0], [0, 1]]")]
    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [["1", "2"], ["3", "4"]]}""", "-2")]
    [TestCase("""{"operation": "inverse", "vectors": [], "matrix": [["2", "1"], ["1", "2"]]}""", "[[2/3, -1/3], [-1/3, 2/3]]")]
    [TestCase("""{"operation": "rref", "vectors": [], "matrix": [["1", "2"], ["2", "4"]]}""", "[[1, 2], [0, 0]]")]
    [TestCase("""{"operation": "rank", "vectors": [], "matrix": [["1", "2"], ["2", "4"]]}""", "1")]
    [TestCase("""{"operation": "null_space", "vectors": [], "matrix": [["1", "2"], ["2", "4"]]}""", "[[-2], [1]]")]
    [TestCase("""{"operation": "solve_linear_system", "vectors": [["5", "1"]], "matrix": [["2", "3"], ["1", "-1"]]}""", "[8/5, 3/5]")]
    [TestCase("""{"operation": "characteristic_polynomial", "vectors": [], "matrix": [["2", "1"], ["1", "2"]]}""", "x ^ 2 - 4 * x + 3")]
    public async Task EveryOperationTakesTheMatricesInTheirOrder(string arguments, string expected)
    {
        var result = await Execute(arguments);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    /// <summary>
    /// Many models pass an empty value for every argument they do not need.
    /// </summary>
    [Test]
    public async Task GivesAnInverseWithItsDecimalsRowByRow()
    {
        var result = await Execute("""{"operation": "inverse", "vectors": [], "coefficients": [], "norm_type": null, "matrix": [["2", "1"], ["1", "2"]], "second_matrix": [], "exponent": null}""");

        Assert.That(result.ToJsonString(), Is.EqualTo("""{"operation":"inverse","matrix":"[[2, 1], [1, 2]]","result":"[[2/3, -1/3], [-1/3, 2/3]]","result_latex":"\\begin{bmatrix}\\frac{2}{3} \u0026 \\frac{-1}{3} \\\\ \\frac{-1}{3} \u0026 \\frac{2}{3}\\end{bmatrix}","decimals":[["0.666666666666667","-0.333333333333333"],["-0.333333333333333","0.666666666666667"]],"digits":15,"verification":"proved"}"""));
    }

    [Test]
    public async Task NamesTheVariableOfACharacteristicPolynomial()
    {
        var result = await Execute("""{"operation": "characteristic_polynomial", "vectors": [], "matrix": [["x", "1"], ["1", "0"]]}""");

        Assert.That(result.ToJsonString(), Is.EqualTo("""{"operation":"characteristic_polynomial","matrix":"[[x, 1], [1, 0]]","result":"t ^ 2 - x * t - 1","result_latex":"{t}^{2}-x t-1","polynomial_variable":"t","verification":"proved"}"""));
    }

    [TestCase("""[["2", "1"], ["1", "2"]]""", """{"operation":"eigenvalues","matrix":"[[2, 1], [1, 2]]","eigenvalues":[{"value":"1","multiplicity":1},{"value":"3","multiplicity":1}],"complete":true,"verification":"proved"}""")]
    [TestCase("""[["1", "1"], ["1", "0"]]""", """{"operation":"eigenvalues","matrix":"[[1, 1], [1, 0]]","eigenvalues":[{"value":"(1 - sqrt(5)) / 2","latex":"\\frac{1-\\sqrt{5}}{2}","decimal":"-0.618033988749895","multiplicity":1},{"value":"(1 \u002B sqrt(5)) / 2","latex":"\\frac{1\u002B\\sqrt{5}}{2}","decimal":"1.61803398874989","multiplicity":1}],"digits":15,"complete":true,"verification":"proved"}""")]
    [TestCase("""[[1, 2, 3], [4, 5, 6], [7, 8, 10]]""", """{"operation":"eigenvalues","matrix":"[[1, 2, 3], [4, 5, 6], [7, 8, 10]]","eigenvalues":[{"root_of":"x ^ 3 - 16 * x ^ 2 - 12 * x \u002B 3","root_of_latex":"{x}^{3}-16 {x}^{2}-12 x\u002B3","decimals":["-0.905740179521758","0.19824686339701","16.7074933161247"],"multiplicity":1}],"polynomial_variable":"x","digits":15,"complete":true,"verification":"proved"}""")]
    public async Task ListsTheEigenvalues(string matrix, string expected)
    {
        var result = await Execute($$"""{"operation": "eigenvalues", "vectors": [], "matrix": {{matrix}}}""");

        Assert.That(result.ToJsonString(), Is.EqualTo(expected));
    }

    /// <remarks>
    /// Whole numbers have no decimals. For the roots of a polynomial, each eigenvector has a list of decimals for each root.
    /// </remarks>
    [TestCase("""[["2", "1"], ["1", "2"]]""", """{"operation":"eigenvectors","matrix":"[[2, 1], [1, 2]]","eigenvalues":[{"value":"1","multiplicity":1,"eigenvectors":[["-1","1"]]},{"value":"3","multiplicity":1,"eigenvectors":[["1","1"]]}],"diagonalizable":true,"complete":true,"verification":"proved"}""")]
    [TestCase("""[["1", "1"], ["0", "1"]]""", """{"operation":"eigenvectors","matrix":"[[1, 1], [0, 1]]","eigenvalues":[{"value":"1","multiplicity":2,"eigenvectors":[["1","0"]]}],"diagonalizable":false,"complete":true,"verification":"proved"}""")]
    [TestCase("""[["0", "1"], ["2", "0"]]""", """{"operation":"eigenvectors","matrix":"[[0, 1], [2, 0]]","eigenvalues":[{"value":"-sqrt(2)","latex":"-\\sqrt{2}","decimal":"-1.4142135623731","multiplicity":1,"eigenvectors":[["1","-sqrt(2)"]],"eigenvector_decimals":[["1","-1.4142135623731"]]},{"value":"sqrt(2)","latex":"\\sqrt{2}","decimal":"1.4142135623731","multiplicity":1,"eigenvectors":[["1","sqrt(2)"]],"eigenvector_decimals":[["1","1.4142135623731"]]}],"digits":15,"diagonalizable":true,"complete":true,"verification":"proved"}""")]
    [TestCase("""[[1, 2, 3], [4, 5, 6], [7, 8, 10]]""", """{"operation":"eigenvectors","matrix":"[[1, 2, 3], [4, 5, 6], [7, 8, 10]]","eigenvalues":[{"root_of":"x ^ 3 - 16 * x ^ 2 - 12 * x \u002B 3","root_of_latex":"{x}^{3}-16 {x}^{2}-12 x\u002B3","decimals":["-0.905740179521758","0.19824686339701","16.7074933161247"],"multiplicity":1,"eigenvectors":[["x ^ 2 - 15 * x \u002B 2","4 * x \u002B 2","7 * x - 3"]],"eigenvector_decimals":[[["16.4064679656265","-1.62296071808703","-9.34018125665231"],["-0.934401132108399","2.79298745358804","-1.61227195622093"],["30.5279331664819","68.829973264499","113.952453212873"]]]}],"polynomial_variable":"x","digits":15,"diagonalizable":true,"complete":true,"verification":"proved"}""")]
    public async Task ListsTheEigenvectors(string matrix, string expected)
    {
        var result = await Execute($$"""{"operation": "eigenvectors", "vectors": [], "matrix": {{matrix}}}""");

        Assert.That(result.ToJsonString(), Is.EqualTo(expected));
    }

    [TestCase("""{"operation": "inverse", "vectors": [], "matrix": [["sqrt(2)", "1"], ["1", "sqrt(2)"]]}""", "[[sqrt(2), -1], [-1, sqrt(2)]]", "passed")]
    [TestCase("""{"operation": "inverse", "vectors": [], "matrix": [["cos(pi/3)", "-sin(pi/3)"], ["sin(pi/3)", "cos(pi/3)"]]}""", "[[1/2, sqrt(3) / 2], [-sqrt(3) / 2, 1/2]]", "passed")]
    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [[2, 1, 0, 0, 0], [1, 2, 1, 0, 0], [0, 1, 2, 1, 0], [0, 0, 1, 2, 1], [0, 0, 0, 1, 2]]}""", "6", "proved")]
    public async Task ResultsWithRootsStayExact(string arguments, string expected, string verification)
    {
        var result = await Execute(arguments);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo(verification));
        }
    }

    [Test]
    public async Task ShowsEveryArgumentItComputedWith()
    {
        var product = await Execute("""{"operation": "multiply_matrices", "vectors": [], "matrix": [["1/2", "0.5"]], "second_matrix": [["2*x"], ["1"]]}""");
        var power = await Execute("""{"operation": "power", "vectors": [], "matrix": [["2"]], "exponent": -2}""");
        var system = await Execute("""{"operation": "solve_linear_system", "vectors": [["1"]], "matrix": [["2"]]}""");
        var scaled = await Execute("""{"operation": "scale_matrix", "vectors": [], "matrix": [["2"]], "coefficients": ["sqrt(2)"]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(product, "matrix"), Is.EqualTo("[[1 / 2, 1/2]]"), "The first entry was written as a division, and the second one as a number.");
            Assert.That(Text(product, "second_matrix"), Is.EqualTo("[[2 * x], [1]]"));
            Assert.That(Text(product, "result"), Is.EqualTo("[[(2 * x + 1) / 2]]"));
            Assert.That(power["exponent"]!.GetValue<int>(), Is.EqualTo(-2));
            Assert.That(Text(power, "result"), Is.EqualTo("[[1/4]]"));
            Assert.That(system.Select(property => property.Key), Is.EqualTo(new[] { "operation", "matrix", "vectors", "solutions", "result", "result_latex", "decimals", "digits", "verification" }));
            Assert.That(Texts(system, "vectors"), Is.EqualTo(new[] { "[1]" }));
            Assert.That(Texts(scaled, "coefficients"), Is.EqualTo(new[] { "sqrt(2)" }));
        }
    }

    /// <summary>
    /// A matrix which the tool writes longer than the model did, e.g., with spaces, is no reason to refuse the call.
    /// </summary>
    [Test]
    public async Task LeavesOutAMatrixWhichIsTooLongToBeRepeated()
    {
        var sum = string.Join('+', Enumerable.Repeat("x", 90));

        var result = await Execute($$"""{"operation": "trace", "vectors": [], "matrix": [{{string.Join(',', Enumerable.Repeat(Entries(10, $"\"{sum}\""), 10))}}]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ContainsKey("matrix"), Is.False);
            Assert.That(Text(result, "result"), Is.EqualTo("900 * x"));
        }
    }

    [Test]
    public async Task SaysForWhichValuesASystemHasTheSolution()
    {
        var general = await Execute("""{"operation": "solve_linear_system", "vectors": [["1", "1"]], "matrix": [["t", "1"], ["1", "t"]]}""");
        var many = await Execute("""{"operation": "solve_linear_system", "vectors": [["1", "1"]], "matrix": [["1", "1"], ["1", "1"]]}""");
        var none = await Execute("""{"operation": "solve_linear_system", "vectors": [["1", "1"]], "matrix": [["-1", "1"], ["1", "-1"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(general, "solutions"), Is.EqualTo("one"));
            Assert.That(Text(general, "result"), Is.EqualTo("[1 / (t + 1), 1 / (t + 1)]"));
            Assert.That(Text(general, "condition"), Is.EqualTo("not (t + 1) * (t - 1) = 0"));
            Assert.That(Texts(general, "issues"), Has.Some.Contains("the system can have no solution, or further ones"));

            Assert.That(Text(many, "solutions"), Is.EqualTo("infinitely_many"));
            Assert.That(Text(many, "result"), Is.EqualTo("[1 - p_1, p_1]"));
            Assert.That(Texts(many, "free_parameters"), Is.EqualTo(new[] { "p_1" }));
            Assert.That(many.ContainsKey("condition"), Is.False);

            Assert.That(none.ToJsonString(), Is.EqualTo("""{"operation":"solve_linear_system","matrix":"[[-1, 1], [1, -1]]","vectors":["[1, 1]"],"solutions":"none","verification":"proved"}"""));
        }
    }

    [TestCase("""{"operation": "determinant", "matrix": [["1 + i", "1"], ["1", "1 - i"]]}""", "1")]
    [TestCase("""{"operation": "rank", "matrix": [["1", "i"], ["i", "-1"]]}""", "1")]
    public async Task AMatrixMayHaveComplexEntries(string arguments, string expected)
    {
        Assert.That(Text(await Execute(arguments.Replace("\"matrix\"", "\"vectors\": [], \"matrix\"", StringComparison.Ordinal)), "result"), Is.EqualTo(expected));
    }

    [TestCase("""{"operation": "inverse", "vectors": [], "matrix": [["1", "2"], ["2", "4"]]}""", "The matrix has no inverse: its determinant is 0.")]
    [TestCase("""{"operation": "power", "vectors": [], "matrix": [["1", "2"], ["2", "4"]], "exponent": -3}""", "The matrix has no inverse: its determinant is 0.")]
    [TestCase("""{"operation": "trace", "vectors": [], "matrix": [["1", "2"], ["2x", "4"]]}""", "Argument 'matrix, row 2, column 1' ")]
    [TestCase("""{"operation": "add_matrices", "vectors": [], "matrix": [["1", "2"]], "second_matrix": [["1", ""]]}""", "Argument 'second_matrix, row 1, column 2' is empty.")]
    public async Task ARefusalNamesTheEntryOfAMatrixOrTheReason(string arguments, string expected)
    {
        Assert.That(await Refusal(arguments), Does.StartWith(expected));
    }

    [TestCase("""{"operation": "determinant", "matrix": [["1"]]}""", "Missing required argument 'vectors'.")]
    [TestCase("""{"operation": "determinant", "vectors": []}""", """Argument 'matrix' is required for the operation 'determinant': it is the list of the rows of the matrix, such as [["1", "2"], ["3", "4"]].""")]
    [TestCase("""{"operation": "determinant", "vectors": [["1", "2"], ["3", "4"]]}""", """Argument 'matrix' is required for the operation 'determinant': it is the list of the rows of the matrix, such as [["1", "2"], ["3", "4"]].""")]
    [TestCase("""{"operation": "determinant", "vectors": [["1"]], "matrix": [["1"]]}""", "The operation 'determinant' takes no vectors, but argument 'vectors' has 1.")]
    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [["1", "2"]]}""", "The operation 'determinant' takes a matrix with as many rows as columns, but the matrix has 1 rows and 2 columns.")]
    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [["1"]], "exponent": 2}""", "Argument 'exponent' is not used by the operation 'determinant'. Leave it out.")]
    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [["1"]], "second_matrix": [["1"]]}""", "Argument 'second_matrix' is not used by the operation 'determinant'. Leave it out.")]
    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [["1"]], "coefficients": ["2"]}""", "Argument 'coefficients' is not used by the operation 'determinant'. Leave it out.")]
    [TestCase("""{"operation": "power", "vectors": [], "matrix": [["1"]]}""", "Argument 'exponent' is required for the operation 'power': it names the power of the matrix.")]
    [TestCase("""{"operation": "power", "vectors": [], "matrix": [["1"]], "exponent": 1001}""", "Argument 'exponent' must be a whole number from -1,000 to 1,000, but was 1001. Leave it out for any operation but power.")]
    [TestCase("""{"operation": "scale_matrix", "vectors": [], "matrix": [["1"]]}""", "Argument 'coefficients' is required for the operation 'scale_matrix': it names the number the matrix is multiplied by.")]
    [TestCase("""{"operation": "scale_matrix", "vectors": [], "matrix": [["1"]], "coefficients": ["1", "2"]}""", "The operation 'scale_matrix' takes a single coefficient, but argument 'coefficients' has 2.")]
    [TestCase("""{"operation": "add_matrices", "vectors": [], "matrix": [["1"]]}""", """Argument 'second_matrix' is required for the operation 'add_matrices': it is the list of the rows of the second matrix, such as [["1", "2"], ["3", "4"]].""")]
    [TestCase("""{"operation": "add_matrices", "vectors": [], "matrix": [["1", "2"]], "second_matrix": [["1"], ["2"]]}""", "The operation 'add_matrices' takes two matrices of the same size, but the matrix has 1 rows and 2 columns, and the second matrix has 2 rows and 1 columns.")]
    [TestCase("""{"operation": "multiply_matrices", "vectors": [], "matrix": [["1", "2"]], "second_matrix": [["1", "2"]]}""", "The operation 'multiply_matrices' takes a second matrix with as many rows as the matrix has columns, but the matrix has 1 rows and 2 columns, and the second matrix has 1 rows and 2 columns.")]
    [TestCase("""{"operation": "multiply_matrix_by_vector", "vectors": [["1"]], "matrix": [["1", "2"]]}""", "The operation 'multiply_matrix_by_vector' takes a vector with one entry for each column of the matrix, but the matrix has 1 rows and 2 columns, and the vector has 1 entries.")]
    [TestCase("""{"operation": "solve_linear_system", "vectors": [["1", "2"]], "matrix": [["1", "2"]]}""", "The operation 'solve_linear_system' takes a vector with one entry for each row of the matrix, but the matrix has 1 rows and 2 columns, and the vector has 2 entries.")]
    [TestCase("""{"operation": "solve_linear_system", "vectors": [], "matrix": [["1", "2"]]}""", "The operation 'solve_linear_system' takes exactly one vector, but argument 'vectors' has 0.")]
    [TestCase("""{"operation": "rank", "vectors": [], "matrix": [["1", "2"], ["3"]]}""", """All rows of a matrix have the same number of entries, as in [["1", "2"], ["3", "4"]]. The matrix has 2 in row 1 and 1 in row 2.""")]
    public void RefusesMatricesWhichDoNotFitTheOperation(string arguments, string expected)
    {
        Assert.That(RequestRefusal(arguments), Is.EqualTo(expected));
    }

    [Test]
    public async Task RefusesMatricesWhichAreTooLargeOrTooLong()
    {
        var longEntry = new string('1', (MathLimits.MAX_MATRIX_INPUT_LENGTH / 400) + 1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RequestRefusal($$"""{"operation": "rank", "vectors": [], "matrix": [{{Entries(21)}}]}"""), Is.EqualTo("The matrix has 1 rows and 21 columns, but the tool computes exactly with at most 20 of each. Only eigenvalues, eigenvectors, svd, condition_number, and least_squares take a larger one, and compute numerically with it."));
            Assert.That(RequestRefusal($$"""{"operation": "rank", "vectors": [], "matrix": [{{string.Join(',', Enumerable.Repeat(Entries(20, $"\"{longEntry}\""), 20))}}]}"""), Is.EqualTo("All entries and coefficients together have 20,400 characters, but at most 20,000 are read."));
            Assert.That(await Refusal($$"""{"operation": "rank", "vectors": [], "matrix": [{{Entries(11, "\"sqrt(2)\"")}}]}"""), Does.Contain("at most 10"));
            Assert.That(RequestRefusal($$"""{"operation": "eigenvalues", "vectors": [], "matrix": [{{string.Join(',', Enumerable.Repeat(Entries(1_501), 1_501))}}]}"""), Is.EqualTo("The matrix has 1,501 rows and 1,501 columns, but the tool takes at most 1,500 of each."));
        }
    }

    [Test]
    public void RefusesMoreThanOneCallTakes()
    {
        var longVector = Entries(MathLimits.MAX_VECTOR_LENGTH + 1);
        var manyVectors = Entries(MathLimits.MAX_VECTORS + 1, "[\"1\"]");
        var longEntry = new string('1', (MathLimits.MAX_VECTOR_INPUT_LENGTH / MathLimits.MAX_VECTOR_LENGTH) + 1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RequestRefusal($$"""{"operation": "norm", "vectors": [{{longVector}}]}"""), Is.EqualTo("Vector 1 has 101 entries, but a vector has at most 100."));
            Assert.That(RequestRefusal($$"""{"operation": "add_vectors", "vectors": {{manyVectors}}}"""), Is.EqualTo("Argument 'vectors' has 21 vectors, but one call takes at most 20."));
            Assert.That(RequestRefusal($$"""{"operation": "norm", "vectors": [{{Entries(MathLimits.MAX_VECTOR_LENGTH, $"\"{longEntry}\"")}}]}"""), Is.EqualTo("All entries and coefficients together have 20,100 characters, but at most 20,000 are read."));
        }
    }

    [Test]
    public async Task ALargeVectorIsComputedOrRefusedBeforeItTakesLong()
    {
        var numbers = string.Join(',', Enumerable.Range(1, 100).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"{number}/7\"")));
        var variables = string.Join(',', Enumerable.Range(1, 100).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"x_{number}\"")));
        var normalized = await Execute($$"""{"operation": "normalize", "vectors": [[{{numbers}}]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(normalized, "decimals"), Has.Exactly(100).Items);
            Assert.That(Text(normalized, "verification"), Is.EqualTo("passed"));
            Assert.That(await Refusal($$"""{"operation": "normalize", "vectors": [[{{variables}}]]}"""), Does.EndWith("but at most 5,000 are computed exactly."));
        }
    }

    [Test]
    public async Task ALongResultIsStoredAndComesBackRounded()
    {
        using var place = new TemporaryResultPlace();
        var entries = string.Join(',', Enumerable.Range(1, 26).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"sqrt({number})\"")));

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [[{{entries}}]], "coefficients": ["1/3"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        var stored = result.StoredResults.Single();
        await using var reader = await place.Store.OpenAsync(stored, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.Select(property => property.Key), Is.EqualTo(new[] { "operation", "vectors", "coefficients", "stored_result", "decimals", "digits", "verification" }));
            Assert.That(Text(json, "stored_result"), Is.EqualTo("r1"));
            Assert.That(Texts(json, "decimals"), Has.Exactly(26).Items);
            Assert.That(Texts(json, "decimals").Take(4), Is.EqualTo(new[] { "0.3333", "0.4714", "0.5774", "0.6667" }));
            Assert.That(json["digits"]!.GetValue<int>(), Is.EqualTo(4));

            Assert.That(stored, Is.EqualTo(new StoredCalculationResult { Id = "r1", ToolCallId = "call-1", Name = "result", ToolId = "linear_algebra", Operation = "scale_vector", Kind = CalculationResultKind.VECTOR, RowCount = 26, ColumnCount = 1 }));
            Assert.That(reader.Header.Digits, Is.EqualTo(15));
            Assert.That(rows, Has.Count.EqualTo(26));
            Assert.That(rows[1].Exact, Is.EqualTo(new[] { "sqrt(2) / 3" }));
            Assert.That(rows[1].Decimals, Is.EqualTo(new[] { "0.471404520791032" }));
        }
    }

    [Test]
    public async Task AResultOfTheUsualLengthIsNotStored()
    {
        using var place = new TemporaryResultPlace();

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [{{Entries(25, "\"1/3\"")}}], "coefficients": ["1"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StoredResults, Is.Empty);
            Assert.That(json.ContainsKey("stored_result"), Is.False);
            Assert.That(json.ContainsKey("result"), Is.True);
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("0.333333333333333"));
            Assert.That(File.Exists(place.PathOf("r1")), Is.False);
        }
    }

    [TestCase("123456789", "decimals", TestName = "ALongResultOfWholeNumbersKeepsAllDigits")]
    [TestCase("123456789*x", null, TestName = "ALongResultWithVariablesKeepsItsEntries")]
    public async Task ALongResultStaysExactWhereRoundingDoesNotHelp(string entry, string? decimals)
    {
        using var place = new TemporaryResultPlace();

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [{{Entries(26, $"\"{entry}\"")}}], "coefficients": ["1"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(json, "stored_result"), Is.EqualTo("r1"));
            Assert.That(Text(json, "result"), Does.StartWith("[123456789"));
            Assert.That(json.ContainsKey("result_latex"), Is.True);
            Assert.That(json.ContainsKey("decimals"), Is.EqualTo(decimals is not null));
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("123456789"));
        }

        await using var reader = await place.Store.OpenAsync(result.StoredResults.Single(), CancellationToken.None);
        var row = await reader.ReadRowsAsync().FirstAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header.Digits, Is.EqualTo(decimals is null ? null : 15));
            Assert.That(row.Decimals is null, Is.EqualTo(decimals is null));
        }
    }

    [Test]
    public async Task ALongResultKeepsItsConditionInTheFile()
    {
        using var place = new TemporaryResultPlace();

        var result = await Run($$"""{"operation": "normalize", "vectors": [["a", "b", {{Entries(24, "\"0\"")[1..^1]}}]]}""", place.Store);

        await using var reader = await place.Store.OpenAsync(result.StoredResults.Single(), CancellationToken.None);
        var condition = Text((JsonObject)result.JsonContent!, "condition");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(condition, Is.EqualTo("not (a = 0 and b = 0)"));
            Assert.That(reader.Header.Condition, Is.EqualTo(condition));
        }
    }

    [Test]
    public async Task ALongResultWithoutAStoreKeepsAllDigits()
    {
        var json = await Execute($$"""{"operation": "scale_vector", "vectors": [{{Entries(26, "\"1/3\"")}}], "coefficients": ["1"]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.ContainsKey("stored_result"), Is.False);
            Assert.That(json.ContainsKey("result"), Is.True);
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("0.333333333333333"));
            Assert.That(json.ContainsKey("issues"), Is.False, "Where no chat keeps results, nobody expects an ID.");
        }
    }

    [Test]
    public async Task ALongResultWhichCannotBeStoredKeepsAllDigits()
    {
        using var place = new TemporaryResultPlace();
        place.LastNumber = ulong.MaxValue;

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [{{Entries(26, "\"1/3\"")}}], "coefficients": ["1"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StoredResults, Is.Empty);
            Assert.That(json.ContainsKey("stored_result"), Is.False);
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("0.333333333333333"));
            Assert.That(json["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(Texts(json, "issues"), Is.EqualTo(new[] { "The result was not stored, so no ID names it. Its file could not be written." }));
        }
    }
}