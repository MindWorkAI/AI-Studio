using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what the model reads of a result of linear_algebra, depending on its kind, its length, and whether it was stored.
/// </summary>
[TestFixture]
public sealed class LinearAlgebraAnswerTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static readonly StoredCalculationResult STORED = new() { Id = "r1" };

    private static Entity[] Entries(params string[] entries) => [..entries.Select(entry => EntryReader.Read(entry, "matrix"))];

    private static LinearAlgebraResult Matrix(int columnCount, string? text, string? latex, string[] entries, string[] decimals) => new(LinearAlgebraShape.MATRIX, text, latex, SymbolicVerification.PROVED)
    {
        Entries = Entries(entries),
        ColumnCount = columnCount,
        Decimals = decimals,
        RoundedDecimals = [..decimals.Select(text => text[..Math.Min(text.Length, 6)])],
        Digits = 15,
    };

    private static Task<LinearAlgebraAnswer> AnswerAsync(Func<LinearAlgebraResult> result, params string[] issues) => SERVICE.ComputeAsync(_ => new LinearAlgebraAnswer("inverse", new() { ["operation"] = "inverse" }, result(), [], issues));

    private static async Task<string> JsonAsync(Func<LinearAlgebraResult> result, StoredCalculationResult? stored = null) => (await AnswerAsync(result)).ToJson(stored).ToJsonString();

    [Test]
    public async Task AShortMatrixComesWithItsDecimalsRowByRow()
    {
        var json = await JsonAsync(() => Matrix(2, "[[1 / 3, 2]]", @"\begin{bmatrix}\frac{1}{3} & 2\end{bmatrix}", ["1/3", "2"], ["0.333333333333333", "2"]));

        Assert.That(json, Is.EqualTo("""{"operation":"inverse","result":"[[1 / 3, 2]]","result_latex":"\\begin{bmatrix}\\frac{1}{3} \u0026 2\\end{bmatrix}","decimals":[["0.333333333333333","2"]],"digits":15,"verification":"proved"}"""));
    }

    [TestCase(4)]
    [TestCase(26)]
    public async Task AMatrixOfWholeNumbersNeedsNoDecimals(int rowCount)
    {
        string[] entries = [..Enumerable.Repeat("7", rowCount)];
        var answer = await AnswerAsync(() => Matrix(1, "the matrix", "its LaTeX", entries, entries));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.IsWorthStoring, Is.EqualTo(rowCount > 25));
            Assert.That(answer.ToJson(answer.IsWorthStoring ? STORED : null).ContainsKey("decimals"), Is.False);
            Assert.That(answer.ToJson(answer.IsWorthStoring ? STORED : null)["result"]!.GetValue<string>(), Is.EqualTo("the matrix"));
        }
    }

    [Test]
    public async Task ALongMatrixComesRoundedOnceItIsStored()
    {
        string[] entries = [..Enumerable.Repeat("1/3", 30)];
        string[] decimals = [..Enumerable.Repeat("0.333333333333333", 30)];
        var answer = await AnswerAsync(() => Matrix(5, "the matrix", "its LaTeX", entries, decimals));

        var stored = answer.ToJson(STORED);
        var notStored = answer.ToJson();
        var newResult = answer.ToNewResult("call-1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.Select(property => property.Key), Is.EqualTo(new[] { "operation", "stored_result", "decimals", "digits", "verification" }));
            Assert.That(stored["decimals"]!.AsArray(), Has.Exactly(6).Items);
            Assert.That(stored["decimals"]![5]!.ToJsonString(), Is.EqualTo("""["0.3333","0.3333","0.3333","0.3333","0.3333"]"""));
            Assert.That(stored["digits"]!.GetValue<int>(), Is.EqualTo(4));

            Assert.That(notStored.Select(property => property.Key), Is.EqualTo(new[] { "operation", "result", "result_latex", "decimals", "digits", "verification" }));
            Assert.That(notStored["decimals"]![5]![4]!.GetValue<string>(), Is.EqualTo("0.333333333333333"));

            Assert.That(newResult.Kind, Is.EqualTo(CalculationResultKind.MATRIX));
            Assert.That(newResult.RowCount, Is.EqualTo(6));
            Assert.That(newResult.ColumnCount, Is.EqualTo(5));
            Assert.That(newResult.Rows.ToList(), Has.Count.EqualTo(6).And.All.Matches<CalculationResultRow>(row => row is { Exact.Count: 5, Decimals.Count: 5 }));
        }
    }

    [Test]
    public async Task AShortResultWhichIsTooLongToBeWrittenIsStoredAsWell()
    {
        var answer = await AnswerAsync(() => Matrix(2, null, null, ["sqrt(2)", "sqrt(3)"], ["1.4142135623731", "1.73205080756888"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.IsWorthStoring, Is.True);
            Assert.That(answer.ToJson(STORED).ToJsonString(), Is.EqualTo("""{"operation":"inverse","stored_result":"r1","decimals":[["1.4142135623731","1.73205080756888"]],"digits":15,"verification":"proved","issues":["\u0027result\u0027 is left out, since it has more than 20,000 characters.","\u0027result_latex\u0027 is left out, since it has more than 20,000 characters."]}"""));
            Assert.That(answer.ToJson()["decimals"]![0]![1]!.GetValue<string>(), Is.EqualTo("1.73205080756888"), "Without a store, the decimals are all there is.");
        }
    }

    [Test]
    public async Task OnlyTheFormWhichIsTooLongIsLeftOut()
    {
        var json = (await AnswerAsync(() => Matrix(1, "[[x]]", null, ["x"], []))).ToJson();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["result"]!.GetValue<string>(), Is.EqualTo("[[x]]"));
            Assert.That(json.ContainsKey("result_latex"), Is.False);
            Assert.That(json["issues"]!.AsArray(), Has.Exactly(1).Items);
        }
    }

    [Test]
    public async Task ALongResultWithVariablesIsNamedByItsIdOnly()
    {
        // The tool writes a sum with spaces, which makes this entry longer than one it reads:
        var answer = await AnswerAsync(() => Matrix(2, null, null, ["x", $"x+{new string('1', MathLimits.MAX_EXPRESSION_LENGTH - 2)}"], []));

        var json = answer.ToJson(STORED);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.Select(property => property.Key), Is.EqualTo(new[] { "operation", "stored_result", "verification", "issues" }));
            Assert.That(json["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Does.Contain("The stored result r1 has entries of more than 2,000 characters, so it can be read, but no tool can compute with it."));
            Assert.That(answer.ToNewResult("call-1").Rows.Single().Decimals, Is.Null);
            Assert.That(() => answer.ToJson(), Throws.TypeOf<MathComputationException>().With.Message.EqualTo("The exact result has more than 20,000 characters. The tool returns such a result only as a stored one, and this one was not stored."));
        }
    }

    [Test]
    public async Task ASystemWithoutASolutionHasNoResult()
    {
        var json = await JsonAsync(() => new(LinearAlgebraShape.NONE, null, null, SymbolicVerification.PROVED) { Solutions = SolutionCount.NONE });

        Assert.That(json, Is.EqualTo("""{"operation":"inverse","solutions":"none","verification":"proved"}"""));
    }

    [Test]
    public async Task TheFactsOfAResultStandNextToIt()
    {
        var solution = await JsonAsync(() => new(LinearAlgebraShape.VECTOR, "[p_1, 1]", "its LaTeX", SymbolicVerification.PROVED) { Entries = Entries("p_1", "1"), Solutions = SolutionCount.INFINITELY_MANY, FreeParameters = ["p_1"] });
        var single = await JsonAsync(() => new(LinearAlgebraShape.VECTOR, "[1]", "its LaTeX", SymbolicVerification.PROVED) { Entries = Entries("1"), Solutions = SolutionCount.ONE, FreeParameters = [], Decimals = ["1"], Digits = 15 });
        var echelon = await JsonAsync(() => Matrix(2, "[[1, 0]]", "its LaTeX", ["1", "0"], ["1", "0"]) with { PivotColumns = [1] });
        var nullSpace = await JsonAsync(() => new(LinearAlgebraShape.NONE, null, null, SymbolicVerification.PROVED) { Dimension = 0 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(solution, Is.EqualTo("""{"operation":"inverse","solutions":"infinitely_many","result":"[p_1, 1]","result_latex":"its LaTeX","free_parameters":["p_1"],"verification":"proved"}"""));
            Assert.That(single, Is.EqualTo("""{"operation":"inverse","solutions":"one","result":"[1]","result_latex":"its LaTeX","decimals":["1"],"digits":15,"verification":"proved"}"""));
            Assert.That(echelon, Is.EqualTo("""{"operation":"inverse","result":"[[1, 0]]","result_latex":"its LaTeX","pivot_columns":[1],"verification":"proved"}"""));
            Assert.That(nullSpace, Is.EqualTo("""{"operation":"inverse","dimension":0,"verification":"proved"}"""));
        }
    }
}