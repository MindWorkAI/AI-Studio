using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how AI Studio lets its runtime compute with a matrix.
/// </summary>
/// <remarks>
/// The requests and answers are spelled out as the runtime reads and sends them, see
/// runtime/src/mathematics/linear_algebra.rs: neither side notices on its own when the other one changes a name.
/// </remarks>
[TestFixture]
public sealed class NumericalLinearAlgebraClientTests
{
    private static readonly NumericalLinearAlgebraRequest REQUEST = new(NumericalLinearAlgebraOperation.EIGENVALUES, new(1, 1, [2]));

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;

    [SetUp]
    public void StartRuntime()
    {
        this.runtime = new FakeRuntime(string.Empty);
        this.rustService = new RustService(this.runtime);
        this.rustService.SetLogger(NullLogger<RustService>.Instance);
    }

    [TearDown]
    public void StopRuntime()
    {
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task ARequestHasTheNamesOfTheRuntime()
    {
        await this.rustService.ComputeWithMatrixAsync(new(NumericalLinearAlgebraOperation.LEAST_SQUARES, new(2, 1, [1, 0.1], [0, -2], 1e-9, 0.5), new(2, 1, [3, 1e-300]), WithVectors: true));
        await this.rustService.ComputeWithMatrixAsync(new(NumericalLinearAlgebraOperation.SINGULAR_VALUES, new(1, 1, [5])));

        Assert.That(this.runtime.ComputedMatrices, Is.EqualTo(new[]
        {
            """{"operation":"LeastSquares","matrix":{"rows":2,"columns":1,"real":[1,0.1],"imaginary":[0,-2],"relative_error":1E-09,"absolute_error":0.5},"right_side":{"rows":2,"columns":1,"real":[3,1E-300],"imaginary":null,"relative_error":0,"absolute_error":0},"with_vectors":true}""",
            """{"operation":"SingularValues","matrix":{"rows":1,"columns":1,"real":[5],"imaginary":null,"relative_error":0,"absolute_error":0},"right_side":null,"with_vectors":false}""",
        }));
    }

    [Test]
    public async Task EigenvaluesArriveWithTheirErrorsAndVectors()
    {
        this.runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","eigenvalues":{"real":[0.0,0.0,3.0],"imaginary":[-1.0,1.0,0.0],"errors":[1e-16,null,2e-16],"groups":[[0,1]],"vectors":{"rows":1,"columns":3,"real":[1.0,0.5,0.25],"imaginary":null},"vector_errors":[null,null,3e-16]},"singular_values":null,"least_squares":null}""";
        var answer = await this.rustService.ComputeWithMatrixAsync(REQUEST);
        var found = answer.Eigenvalues!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((answer.Success, answer.Failure, answer.SingularValues, answer.LeastSquares), Is.EqualTo((true, NumericalFailure.NONE, (NumericalSingularValues?)null, (NumericalLeastSquares?)null)));
            Assert.That(found.Real, Is.EqualTo(new[] { 0.0, 0.0, 3.0 }));
            Assert.That(found.Imaginary, Is.EqualTo(new[] { -1.0, 1.0, 0.0 }));
            Assert.That(found.Errors, Is.EqualTo(new double?[] { 1e-16, null, 2e-16 }));
            Assert.That(found.Groups, Is.EqualTo(new[] { new[] { 0, 1 } }));
            Assert.That((found.Vectors!.Rows, found.Vectors.Columns, found.Vectors.Imaginary), Is.EqualTo((1, 3, (IReadOnlyList<double>?)null)));
            Assert.That(found.Vectors.Real, Is.EqualTo(new[] { 1, 0.5, 0.25 }));
            Assert.That(found.VectorErrors, Is.EqualTo(new double?[] { null, null, 3e-16 }));
        }
    }

    [Test]
    public async Task SingularValuesArriveWithTheConditionNumber()
    {
        this.runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","eigenvalues":null,"singular_values":{"values":[4.0,2.0],"error":1e-15,"rank":2,"groups":[],"condition":{"value":2.0,"error":null},"left":{"rows":1,"columns":1,"real":[1.0],"imaginary":null},"right":null,"vector_errors":[1e-15,2e-15]},"least_squares":null}""";
        var found = (await this.rustService.ComputeWithMatrixAsync(REQUEST)).SingularValues!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Values, Is.EqualTo(new[] { 4.0, 2.0 }));
            Assert.That((found.Error, found.Rank, found.Condition, found.Right), Is.EqualTo((1e-15, 2, new NumericalCondition(2, null), (NumericalMatrix?)null)));
            Assert.That(found.Groups, Is.Empty);
            Assert.That(found.Left!.Real, Is.EqualTo(new[] { 1.0 }));
            Assert.That(found.VectorErrors, Is.EqualTo(new double?[] { 1e-15, 2e-15 }));
        }
    }

    [Test]
    public async Task LeastSquaresArriveWithOrWithoutASolution()
    {
        this.runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","eigenvalues":null,"singular_values":null,"least_squares":{"rank":1,"solution":{"values":[1.5],"errors":[1e-16],"residual":0.25,"residual_error":2e-16}}}""";
        var solved = (await this.rustService.ComputeWithMatrixAsync(REQUEST)).LeastSquares!;
        this.runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","eigenvalues":null,"singular_values":null,"least_squares":{"rank":1,"solution":null}}""";
        var open = (await this.rustService.ComputeWithMatrixAsync(REQUEST)).LeastSquares!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(solved.Solution!.Values, Is.EqualTo(new[] { 1.5 }));
            Assert.That(solved.Solution.Errors, Is.EqualTo(new[] { 1e-16 }));
            Assert.That((solved.Rank, solved.Solution.Residual, solved.Solution.ResidualError), Is.EqualTo((1, 0.25, 2e-16)));
            Assert.That(open, Is.EqualTo(new NumericalLeastSquares(1, null)));
        }
    }

    [TestCase("NOT_VERIFIED", NumericalFailure.NOT_VERIFIED)]
    [TestCase("OUT_OF_RANGE", NumericalFailure.OUT_OF_RANGE)]
    [TestCase("SOMETHING_NEW", NumericalFailure.UNKNOWN)]
    public async Task AMatrixWithoutAResultArrivesWithTheReason(string code, NumericalFailure expected)
    {
        this.runtime.ComputedMatrix = $$"""{"success":true,"message":"","failure":"{{code}}","eigenvalues":null,"singular_values":null,"least_squares":null}""";
        var answer = await this.rustService.ComputeWithMatrixAsync(REQUEST);
        Assert.That(answer, Is.EqualTo(new NumericalLinearAlgebraResponse(true, string.Empty, expected)));
    }

    /// <summary>
    /// The runtime names no result at all when its computation was aborted.
    /// </summary>
    [Test]
    public async Task AFailureOfTheRuntimeIsNoResult()
    {
        this.runtime.ComputedMatrix = """{"success":false,"message":"It panicked."}""";
        var aborted = await this.rustService.ComputeWithMatrixAsync(REQUEST);
        this.runtime.ComputedMatrix = null;
        var missing = await this.rustService.ComputeWithMatrixAsync(REQUEST);
        this.runtime.ComputedMatrix = "no JSON";
        var unreadable = await this.rustService.ComputeWithMatrixAsync(REQUEST);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(aborted, Is.EqualTo(NumericalLinearAlgebraResponse.Failed("It panicked.")));
            Assert.That((missing.Success, missing.Eigenvalues), Is.EqualTo((false, (NumericalEigenvalues?)null)));
            Assert.That((unreadable.Success, unreadable.Eigenvalues), Is.EqualTo((false, (NumericalEigenvalues?)null)));
        }
    }

    [Test]
    public void ACancelledCallIsNoFailure()
    {
        this.runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NOT_VERIFIED"}""";
        Assert.That(async () => await this.rustService.ComputeWithMatrixAsync(REQUEST, new(canceled: true)), Throws.InstanceOf<OperationCanceledException>());
    }
}