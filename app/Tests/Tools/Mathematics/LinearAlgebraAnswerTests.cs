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
        RoundedDecimals = [..decimals.Select(number => number[..Math.Min(number.Length, 6)])],
        Digits = 15,
    };

    private static Task<LinearAlgebraAnswer> AnswerAsync(Func<LinearAlgebraResult> result, params string[] issues) => SERVICE.ComputeAsync(_ => new LinearAlgebraAnswer("inverse", new() { ["operation"] = "inverse" }, result(), [], issues));

    private static async Task<string> JsonAsync(Func<LinearAlgebraResult> result, StoredCalculationResult? stored = null) => (await AnswerAsync(result)).ToJson(stored is null ? [] : [new(stored)]).ToJsonString();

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
            Assert.That(answer.Parts, Has.Count.EqualTo(rowCount > 25 ? 1 : 0));
            Assert.That(answer.ToJson([..answer.Parts.Select(_ => new CalculationResultReceipt(STORED))]).ContainsKey("decimals"), Is.False);
            Assert.That(answer.ToJson([..answer.Parts.Select(_ => new CalculationResultReceipt(STORED))])["result"]!.GetValue<string>(), Is.EqualTo("the matrix"));
        }
    }

    [Test]
    public async Task ALongMatrixComesRoundedOnceItIsStored()
    {
        string[] entries = [..Enumerable.Repeat("1/3", 30)];
        string[] decimals = [..Enumerable.Repeat("0.333333333333333", 30)];
        var answer = await AnswerAsync(() => Matrix(5, "the matrix", "its LaTeX", entries, decimals));

        var stored = answer.ToJson([new(STORED)]);
        var notStored = answer.ToJson([]);
        var newResult = answer.ToNewResults("call-1").Single();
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
            Assert.That(answer.Parts, Has.Count.EqualTo(1));
            Assert.That(answer.ToJson([new(STORED)]).ToJsonString(), Is.EqualTo("""{"operation":"inverse","stored_result":"r1","decimals":[["1.4142135623731","1.73205080756888"]],"digits":15,"verification":"proved","issues":["\u0027result\u0027 is left out, since it has more than 20,000 characters.","\u0027result_latex\u0027 is left out, since it has more than 20,000 characters."]}"""));
            Assert.That(answer.ToJson([])["decimals"]![0]![1]!.GetValue<string>(), Is.EqualTo("1.73205080756888"), "Without a store, the decimals are all there is.");
        }
    }

    [Test]
    public async Task OnlyTheFormWhichIsTooLongIsLeftOut()
    {
        var json = (await AnswerAsync(() => Matrix(1, "[[x]]", null, ["x"], []))).ToJson([]);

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

        var json = answer.ToJson([new(STORED)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.Select(property => property.Key), Is.EqualTo(new[] { "operation", "stored_result", "verification", "issues" }));
            Assert.That(json["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Does.Contain("The stored result r1 has entries of more than 2,000 characters, so it can be read, but no exact computation takes it."));
            Assert.That(answer.ToNewResults("call-1").Single().Rows.Single().Decimals, Is.Null);
            Assert.That(() => answer.ToJson([]), Throws.TypeOf<MathComputationException>().With.Message.EqualTo("The exact result has more than 20,000 characters. The tool returns such a result only as a stored one, and this one was not stored."));
        }
    }

    private static Eigenvector Vector(int length, string entry, string? decimalNumber = null) => new(
        [..Enumerable.Repeat(entry, length)],
        decimalNumber is null ? [] : [[..Enumerable.Repeat(decimalNumber, length)]],
        decimalNumber is null ? [] : [[..Enumerable.Repeat(decimalNumber[..Math.Min(decimalNumber.Length, 6)], length)]],
        entry == decimalNumber);

    private static Eigenvalue Value(string text, params Eigenvector[] vectors) => new(text, text, false, 1) { Vectors = vectors };

    private static Eigenvalue RootOf(string text, params Eigenvector[] vectors) => new(text, text, true, 1) { Vectors = vectors };

    private static LinearAlgebraResult Eigen(Entity? condition, params Eigenvalue[] eigenvalues) => new(LinearAlgebraShape.NONE, null, null, SymbolicVerification.PROVED) { Eigenvalues = eigenvalues, Digits = 15, Condition = condition };

    /// <remarks>
    /// The matrix of all eigenvectors which are written out keeps their order, and those of a polynomial hold only for its roots.
    /// </remarks>
    [Test]
    public async Task EachKindOfEigenvectorsIsStoredOnItsOwn()
    {
        var answer = await AnswerAsync(() => Eigen(EntryReader.Read("a", "a").Equalizes(1), Value("1", Vector(10, "2", "2")), Value("1/3", Vector(10, "1/3", "0.333333333333333")), RootOf("x ^ 5 - x - 1", Vector(10, "x ^ 2"))));
        var stored = answer.ToNewResults("call-1").ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.Select(result => result.Name), Is.EqualTo(new[] { "eigenvectors", "eigenvectors of eigenvalue 3" }));
            Assert.That(stored.Select(result => result.Kind), Is.EqualTo(new[] { CalculationResultKind.MATRIX, CalculationResultKind.VECTOR }));
            Assert.That(stored.Select(result => (result.RowCount, result.ColumnCount)), Is.EqualTo(new[] { (10, 2), (10, 1) }));
            Assert.That(stored.Select(result => result.Condition), Is.EqualTo(new[] { "a = 1", "(a = 1) and (x ^ 5 - x - 1 = 0)" }));
            Assert.That(stored.Select(result => result.Digits), Is.EqualTo(new int?[] { 15, null }));
            Assert.That(stored[0].Rows.Last().Exact, Is.EqualTo(new[] { "2", "1/3" }));
            Assert.That(stored[0].Rows.Last().Decimals, Is.EqualTo(new[] { "2", "0.333333333333333" }));
            Assert.That(stored[1].Rows.Last().Exact, Is.EqualTo(new[] { "x ^ 2" }));
            Assert.That(stored[1].Rows.Last().Decimals, Is.Null);
        }
    }

    /// <remarks>
    /// Rounding helps neither whole numbers nor a polynomial without decimals.
    /// </remarks>
    [Test]
    public async Task StoredEigenvectorsComeRounded()
    {
        var answer = await AnswerAsync(() => Eigen(null, Value("1", Vector(10, "2", "2")), Value("1/3", Vector(10, "1/3", "0.333333333333333")), RootOf("x ^ 5 - x - 1", Vector(10, "x ^ 2"))));

        var stored = answer.ToJson([new(STORED), new(new() { Id = "r2" })]);
        var notStored = answer.ToJson([]);
        var halfStored = answer.ToJson([CalculationResultReceipt.NotStored(NotStoredReason.NO_ROOM_LEFT), new(new() { Id = "r2" })]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored["stored_result"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(KeysOf(stored, 0), Is.EqualTo(new[] { "value", "multiplicity", "eigenvectors" }));
            Assert.That(KeysOf(stored, 1), Is.EqualTo(new[] { "value", "multiplicity", "eigenvector_decimals" }));
            Assert.That(stored["eigenvalues"]![1]!["eigenvector_decimals"]![0]![9]!.GetValue<string>(), Is.EqualTo("0.3333"));
            Assert.That(KeysOf(stored, 2), Is.EqualTo(new[] { "root_of", "multiplicity", "stored_result", "eigenvectors" }));
            Assert.That(stored["eigenvalues"]![2]!["stored_result"]!.GetValue<string>(), Is.EqualTo("r2"));
            Assert.That(stored["eigenvector_digits"]!.GetValue<int>(), Is.EqualTo(4));
            Assert.That(stored.ContainsKey("digits"), Is.False, "No decimal has all digits.");
            Assert.That(stored.ContainsKey("issues"), Is.False);

            Assert.That(notStored.ContainsKey("stored_result"), Is.False);
            Assert.That(KeysOf(notStored, 1), Is.EqualTo(new[] { "value", "multiplicity", "eigenvectors", "eigenvector_decimals" }));
            Assert.That(notStored["eigenvalues"]![1]!["eigenvector_decimals"]![0]![9]!.GetValue<string>(), Is.EqualTo("0.333333333333333"));
            Assert.That(notStored["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(notStored.ContainsKey("eigenvector_digits"), Is.False);

            Assert.That(halfStored.ContainsKey("stored_result"), Is.False);
            Assert.That(halfStored["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(halfStored["eigenvalues"]![2]!["stored_result"]!.GetValue<string>(), Is.EqualTo("r2"));
            Assert.That(halfStored["issues"]!.ToJsonString(), Is.EqualTo($"""["The eigenvectors with a value were not stored, so no ID names them. The stored results of a chat take up at most {CalculationResultLimits.MAX_GIGABYTES_PER_PLACE} GB together, and this one takes up more than what is left. There is room again in a new chat, or once the user deleted answers which stored results."]"""));
        }

        static IEnumerable<string> KeysOf(JsonObject json, int position) => json["eigenvalues"]![position]!.AsObject().Select(property => property.Key);
    }

    /// <remarks>
    /// The shortest eigenvectors come first, so that a single long one does not hide all others.
    /// </remarks>
    [Test]
    public async Task EigenvectorsWhichAreTooLongForAnAnswerAreLeftOut()
    {
        var answer = await AnswerAsync(() => Eigen(null, RootOf("x ^ 5 - x - 1", Vector(5, new('1', 4_000))), Value("7", Vector(5, "a"))));

        var stored = answer.ToJson([new(STORED), new(new() { Id = "r2" })]);
        var notStored = answer.ToJson([]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Parts, Has.Count.EqualTo(2), "The length alone is a reason to store them.");
            Assert.That(stored["eigenvalues"]![0]!.AsObject().ContainsKey("eigenvectors"), Is.False);
            Assert.That(stored["eigenvalues"]![1]!["eigenvectors"]!.ToJsonString(), Is.EqualTo("""[["a","a","a","a","a"]]"""));
            Assert.That(stored["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Is.EqualTo(new[] { "The stored result r2 has entries of more than 2,000 characters, so it can be read, but no exact computation takes it.", "'eigenvectors' is left out for eigenvalue 1, since the exact eigenvectors have more than 20,000 characters together." }));
            Assert.That(notStored["issues"]!.AsArray(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AFewShortEigenvectorsAreNotStored() => Assert.That((await AnswerAsync(() => Eigen(null, Value("1", Vector(5, "1/3", "0.333333333333333")), RootOf("x ^ 5 - x - 1", Vector(5, "x"))))).Parts, Is.Empty);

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