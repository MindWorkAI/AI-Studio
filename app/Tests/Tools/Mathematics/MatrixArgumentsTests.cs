using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks how a matrix is read which a model passes, and what counts as none.
/// </summary>
[TestFixture]
public sealed class MatrixArgumentsTests
{
    private const string EXACT_LIMIT = "but the tool computes exactly with at most 20 of each. Only eigenvalues, eigenvectors, svd, condition_number, and least_squares take a larger one, and compute numerically with it.";

    private TemporaryResultPlace place = null!;

    [SetUp]
    public void Prepare() => this.place = new();

    [TearDown]
    public void CleanUp() => this.place.Dispose();

    private MatrixArgument? Read(string json) => MatrixArguments.ReadOptional(DescribedToolCall.Arguments($$"""{"matrix": {{json}}}"""), "matrix", "The matrix", "for any operation with vectors", this.place.Store);

    private void CheckSize(string json, LinearAlgebraOperation operation) => MatrixArguments.CheckSize(this.Read(json), "The matrix", operation);

    private static string Rows(int rowCount, int columnCount) => $"[{string.Join(',', Enumerable.Repeat($"[{string.Join(',', Enumerable.Repeat("1", columnCount))}]", rowCount))}]";

    private Task<StoredCalculationResult> StoreAsync(CalculationResultKind kind, int rowCount, int columnCount) => this.place.AddAsync(new("call-1", "linear_algebra", "transpose", "result", kind, rowCount, columnCount, null, null, SymbolicVerification.PROVED, Enumerable.Repeat(new CalculationResultRow { Exact = [..Enumerable.Repeat("1", columnCount)] }, rowCount)));

    [Test]
    public void KeepsEveryEntryWhereItStands()
    {
        var matrix = this.Read("""[["1", "1/3", " x + 1 "], [1, 0.10, "sqrt(2)"]]""")!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(matrix.Rows, Is.EqualTo(new[] { new[] { "1", "1/3", "x + 1" }, ["1", "0.10", "sqrt(2)"] }));
            Assert.That(matrix.RowCount, Is.EqualTo(2));
            Assert.That(matrix.ColumnCount, Is.EqualTo(3));
            Assert.That(matrix.IsSquare, Is.False);
            Assert.That(matrix.Description, Is.EqualTo("[[1, 1/3, x + 1], [1, 0.10, sqrt(2)]]"));
        }
    }

    [TestCase("null")]
    [TestCase("[]")]
    public void AMatrixMayBeLeftOut(string json) => Assert.That(this.Read(json), Is.Null);

    /// <remarks>
    /// Models send the whole list as a text, or forget one of the two brackets. Such a refusal shows how to write a matrix.
    /// </remarks>
    [TestCase("\"[1, 2], [3, 4]\"", "Argument 'matrix' must be a list of lists, each of them a whole row, i.e., a list of its entries, such as [[\"1\", \"2\"], [\"3\", \"4\"]] for a matrix with two rows and two columns, but was \"[1, 2], [3, 4]\". Leave it out for any operation with vectors.")]
    [TestCase("""["1", "2"]""", "Every value of argument 'matrix' must be a whole row, i.e., a list of its entries, such as [[\"1\", \"2\"], [\"3\", \"4\"]] for a matrix with two rows and two columns, but value 1 was \"1\". Leave it out for any operation with vectors.")]
    [TestCase("""[["1", "2"], ["3"]]""", "All rows of a matrix have the same number of entries, as in [[\"1\", \"2\"], [\"3\", \"4\"]]. The matrix has 2 in row 1 and 1 in row 2.")]
    [TestCase("[[]]", "The matrix has no entries in row 1. A matrix is a list of its rows, such as [[\"1\", \"2\"], [\"3\", \"4\"]].")]
    [TestCase("""[["1", "2"], []]""", "The matrix has no entries in row 2. A matrix is a list of its rows, such as [[\"1\", \"2\"], [\"3\", \"4\"]].")]
    [TestCase("""[["1", true]]""", "Every entry of argument 'matrix' must be a string with a number or a formula, such as \"1/3\", but entry 2 of row 1 was true.")]
    [TestCase("""[[["1", "2"], ["3", "4"]]]""", "Every entry of argument 'matrix' must be a string with a number or a formula, such as \"1/3\", but entry 1 of row 1 was [\"1\", \"2\"].")]
    public void SaysHowAMatrixIsWritten(string json, string expected) => Assert.That(() => this.Read(json), Throws.ArgumentException.With.Message.EqualTo(expected));

    [Test]
    public void RefusesAMatrixWhichIsTooLargeForAnyEntries()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Read(Rows(20, 20))!.IsSquare, Is.True);
            Assert.That(() => this.CheckSize(Rows(20, 20), LinearAlgebraOperation.RANK), Throws.Nothing);
            Assert.That(() => this.CheckSize(Rows(21, 20), LinearAlgebraOperation.RANK), Throws.ArgumentException.With.Message.EqualTo($"The matrix has 21 rows and 20 columns, {EXACT_LIMIT}"));
            Assert.That(() => this.CheckSize(Rows(1, 21), LinearAlgebraOperation.RANK), Throws.ArgumentException.With.Message.EqualTo($"The matrix has 1 rows and 21 columns, {EXACT_LIMIT}"));
            Assert.That(() => this.CheckSize(Rows(21, 21), LinearAlgebraOperation.EIGENVALUES), Throws.Nothing);
            Assert.That(() => this.CheckSize(Rows(1_501, 1), LinearAlgebraOperation.EIGENVECTORS), Throws.ArgumentException.With.Message.EqualTo("The matrix has 1,501 rows and 1 columns, but the tool takes at most 1,500 of each."));
            Assert.That(() => this.CheckSize(Rows(1_501, 2), LinearAlgebraOperation.LEAST_SQUARES), Throws.Nothing, "Measured values have many rows, but few columns.");
            Assert.That(() => MatrixArguments.CheckSize(new([], new() { Kind = CalculationResultKind.MATRIX, RowCount = 1_501, ColumnCount = 1_500 }), "The matrix", LinearAlgebraOperation.SINGULAR_VALUE_DECOMPOSITION), Throws.ArgumentException.With.Message.EqualTo("The matrix has 1,501 rows and 1,500 columns, but the tool takes at most 2,250,000 entries."));
        }
    }

    [Test]
    public async Task AnIdStandsForAWholeMatrix()
    {
        await this.StoreAsync(CalculationResultKind.MATRIX, 2, 3);
        await this.StoreAsync(CalculationResultKind.VECTOR, 4, 1);

        var matrix = this.Read("""[["r1"]]""")!;
        var vector = this.Read("""[["r2"]]""")!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(matrix.Rows, Is.Empty, "The entries are read from the file later.");
            Assert.That(matrix.RowCount, Is.EqualTo(2));
            Assert.That(matrix.ColumnCount, Is.EqualTo(3));
            Assert.That(matrix.Description, Is.EqualTo("r1"));
            Assert.That(vector.RowCount, Is.EqualTo(4), "A vector counts as a matrix with a single column.");
            Assert.That(vector.ColumnCount, Is.EqualTo(1));
        }
    }

    [TestCase("""[["r7"]]""", "The matrix is 'r7', the ID of a stored result which does not exist. The stored results of this conversation: r1 (2 x 3 matrix).")]
    [TestCase("""[["1", "2"], ["3", "r1"]]""", "The matrix has 'r1' as entry 2 of its row 2. This is the ID of a stored result, which stands for a whole matrix and never for one of its entries or rows.")]
    [TestCase("""[["r1"], ["r1"]]""", "The matrix has 'r1' as entry 1 of its row 1. This is the ID of a stored result, which stands for a whole matrix and never for one of its entries or rows.")]
    public async Task RefusesAnIdWhichStandsForNoWholeMatrix(string json, string expected)
    {
        await this.StoreAsync(CalculationResultKind.MATRIX, 2, 3);

        Assert.That(() => this.Read(json), Throws.ArgumentException.With.Message.EqualTo(expected));
    }

    [Test]
    public async Task RefusesAStoredMatrixWhichIsTooLarge()
    {
        await this.StoreAsync(CalculationResultKind.MATRIX, 1_000, 21);

        Assert.That(() => this.CheckSize("""[["r1"]]""", LinearAlgebraOperation.RANK), Throws.ArgumentException.With.Message.EqualTo($"The matrix has 1,000 rows and 21 columns, {EXACT_LIMIT}"), "Nothing of its file is read before.");
    }
}