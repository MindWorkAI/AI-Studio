using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmations of the Mathematics tools say the call is about to do.
/// </summary>
/// <remarks>
/// They show every expression as the model wrote it, and every argument which changes the result in a sentence of
/// its own, such as the bounds of an integral or the side from which a limit approaches.
/// </remarks>
[TestFixture]
public sealed class MathematicsCallDescriptionTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);
    private static readonly CalculateTool CALCULATE = new(SERVICE);
    private static readonly ComputeSymbolicallyTool COMPUTE_SYMBOLICALLY = new(SERVICE, NullLogger<ComputeSymbolicallyTool>.Instance);
    private static readonly LinearAlgebraTool LINEAR_ALGEBRA = new(SERVICE, null!, null!, NullLogger<LinearAlgebraTool>.Instance);
    private static readonly LookUpFormulaTool LOOK_UP_FORMULA = new(SERVICE);
    private static readonly FinancialMathematicsTool FINANCIAL_MATHEMATICS = new(SERVICE);
    private static readonly AmortizationScheduleTool AMORTIZATION_SCHEDULE = new(SERVICE);
    private static readonly DepreciationScheduleTool DEPRECIATION_SCHEDULE = new(SERVICE);

    [TestCase("""{"expression":"547 / 57576"}""", "The AI wants to calculate '[547 / 57576]' to [20] significant digits.")]
    [TestCase("""{"expression":"integral(x^3/(e^x - 1), x, 0, +oo) = pi^4/15","digits":50}""", "The AI wants to calculate '[integral(x^3/(e^x - 1), x, 0, +oo) = pi^4/15]' to [50] significant digits.")]
    public async Task ACalculationNamesItsExpressionAndDigits(string argumentsJson, string expected)
    {
        var description = await CALCULATE.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [TestCase("""{"operation":"net_present_value","cash_flows":[-10000,3000,4200.5],"discount_rate":"0.045"}""", "The AI wants to calculate the net present value of payments at a discount rate of '[4.5 %]' per period. The payments are [-10,000], [3,000], [4,200.5].")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-10000,3000],"discount_rate":"1.06^(1/12) - 1"}""", "The AI wants to calculate the net present value of payments at a discount rate of '[1.06^(1/12) - 1]' per period. The payments are [-10,000], [3,000].")]
    [TestCase("""{"operation":"net_present_value","cash_flows":[-300,100],"repetitions":[1,3],"dates":["2027-01-01","2027-01-31"],"day_count":"30E/360","periods_per_year":12,"discount_rate":0.05}""", "The AI wants to calculate the net present value of payments at a discount rate of '[5 %]' per year. The payments are [-300 (01/01/2027)], [3 × 100 (01/31/2027)]. The time between two regular payments in months is [1]. The AI wants to count the days between the payments by the convention '[30E/360]'.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[196000,-1432.86],"repetitions":[1,1100],"periods_per_year":12}""", "The AI wants to find the internal rate of return of payments, i.e., every interest rate at which they are worth nothing in total. The payments are [196,000], [1,100 × -1,432.86]. The AI also wants the rate per year, which has [12] periods.")]
    [TestCase("""{"operation":"internal_rate_of_return","cash_flows":[-9,1,2,3,4,5,6,7,8,9,10,11,12,13]}""", "The AI wants to find the internal rate of return of payments, i.e., every interest rate at which they are worth nothing in total. There are [14] payments, beginning with [-9], [1], [2], [3], [4], [5], [6], [7], [8], [9], [10], [11].")]
    [TestCase("""{"operation":"interest_rate","cash_flows":[],"number_of_payments":1000,"payment":-200,"present_value":80000,"payment_timing":"end_of_period","periods_per_year":12}""", "The AI wants to find the interest rate of [1,000] equal payments of '[-200]', each at the end of its period. The amount at the start is '[80,000]'. The AI also wants the rate per year, which has [12] periods.")]
    [TestCase("""{"operation":"interest_rate","cash_flows":[],"number_of_payments":12,"payment":-200,"future_value":2500.5,"payment_timing":"beginning_of_period"}""", "The AI wants to find the interest rate of [12] equal payments of '[-200]', each at the beginning of its period. The amount at the end is '[2,500.5]'.")]
    [TestCase("""{"operation":"annual_percentage_rate","cash_flows":[196000,-400],"repetitions":[1,240],"periods_per_year":26}""", "The AI wants to calculate the annual percentage rate of a credit from its payments, as the law of the European Union defines it. The payments are [196,000], [240 × -400]. The time between two regular payments in weeks is [2].")]
    public async Task APaymentIsShownWithItsNumberAndItsDate(string argumentsJson, string expected)
    {
        var description = await FINANCIAL_MATHEMATICS.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [TestCase("""{"loan_amount":200000,"annual_rate":"0.035","periods_per_year":12,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents","currency":"EUR","extra_payment_periods":[],"extra_payment_amounts":[],"number_of_payments":1200}""", "The AI wants to calculate the repayment schedule of a loan of '[200,000.00 €]' with an interest rate of '[3.5 %]' per year, which is repaid in equal payments. The number of payments per year is [12], each due at the end of its period. The total number of payments is [1,200].")]
    [TestCase("""{"loan_amount":9000.5,"annual_rate":"0.05","periods_per_year":4,"repayment":"equal_payments","payment_timing":"beginning_of_period","rounding":"none","extra_payment_periods":[8,4],"extra_payment_amounts":[100,200.125],"payment":500,"first_payment_date":"2027-01-31"}""", "The AI wants to calculate the repayment schedule of a loan of '[9,000.50]' with an interest rate of '[5 %]' per year, which is repaid in equal payments. The number of payments per year is [4], each due at the beginning of its period. Each payment is '[500.00]'. The first payment is due on [01/31/2027]. The extra payments are [200.125 (4)], [100.00 (8)]. The number in brackets says with which payment each of them is due.")]
    [TestCase("""{"loan_amount":9000,"annual_rate":"0.05","periods_per_year":1,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents","currency":"CHF","extra_payment_periods":[],"extra_payment_amounts":[],"initial_repayment_rate":0.02}""", "The AI wants to calculate the repayment schedule of a loan of '[9,000.00 CHF]' with an interest rate of '[5 %]' per year, which is repaid in equal payments. The number of payments per year is [1], each due at the end of its period. The initial repayment is '[2 %]' of the loan per year.")]
    [TestCase("""{"loan_amount":9000,"annual_rate":"0.05","periods_per_year":1,"repayment":"equal_principal","payment_timing":"end_of_period","rounding":"cents","extra_payment_periods":[1,2,3,4,5,6,7,8,9,10,11,12,13],"extra_payment_amounts":[1,1,1,1,1,1,1,1,1,1,1,1,1],"number_of_payments":30}""", "The AI wants to calculate the repayment schedule of a loan of '[9,000.00]' with an interest rate of '[5 %]' per year, of which each payment repays the same part. The number of payments per year is [1], each due at the end of its period. The total number of payments is [30]. There are [13] extra payments, beginning with [1.00 (1)], [1.00 (2)], [1.00 (3)], [1.00 (4)], [1.00 (5)], [1.00 (6)], [1.00 (7)], [1.00 (8)], [1.00 (9)], [1.00 (10)], [1.00 (11)], [1.00 (12)]. The number in brackets says with which payment each of them is due.")]
    [TestCase("""{"loan_amount":9000,"annual_rate":"0.05","periods_per_year":1,"repayment":"interest_only","payment_timing":"end_of_period","rounding":"cents","extra_payment_periods":[],"extra_payment_amounts":[],"number_of_payments":3}""", "The AI wants to calculate the repayment schedule of a loan of '[9,000.00]' with an interest rate of '[5 %]' per year, which is repaid as a whole with the last payment. The number of payments per year is [1], each due at the end of its period. The total number of payments is [3].")]
    public async Task ALoanIsShownWithItsTerms(string argumentsJson, string expected)
    {
        var description = await AMORTIZATION_SCHEDULE.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [TestCase("""{"cost":30000,"residual_value":7500,"useful_life":10,"method":"straight_line","months_in_first_year":3,"rounding":"cents","currency":"EUR","outputs":[],"first_year":2027}""", "The AI wants to calculate the depreciation schedule of an asset which cost '[30,000.00 €]' and is worth '[7,500.00 €]' at the end. Each year takes the same amount. The useful life in months is [120]. The number of months which count in the first year is [3]. The schedule begins in the year [2027].")]
    [TestCase("""{"cost":30000,"residual_value":7500,"useful_life":10,"method":"declining_balance","months_in_first_year":12,"rounding":"cents","outputs":[]}""", "The AI wants to calculate the depreciation schedule of an asset which cost '[30,000.00]' and is worth '[7,500.00]' at the end. Each year takes the same share of the book value, so that the value at the end is reached. The useful life in months is [120]. The number of months which count in the first year is [12].")]
    [TestCase("""{"cost":30000,"residual_value":0,"useful_life":10,"method":"declining_balance","months_in_first_year":12,"rounding":"cents","outputs":[],"rate":"2/7"}""", "The AI wants to calculate the depreciation schedule of an asset which cost '[30,000.00]' and is worth '[0.00]' at the end. Each year takes '[2/7]' of the book value. The useful life in months is [120]. The number of months which count in the first year is [12].")]
    [TestCase("""{"cost":30000,"residual_value":0,"useful_life":"33.33","method":"declining_balance_then_straight_line","months_in_first_year":12,"rounding":"cents","outputs":[],"rate":0.3}""", "The AI wants to calculate the depreciation schedule of an asset which cost '[30,000.00]' and is worth '[0.00]' at the end. Each year takes '[30 %]' of the book value, until spreading the rest evenly takes more. The useful life in months is [400]. The number of months which count in the first year is [12].")]
    [TestCase("""{"cost":30000,"residual_value":0,"useful_life":3,"method":"units_of_production","months_in_first_year":12,"rounding":"cents","outputs":[12000.5,15000],"total_output":100000}""", "The AI wants to calculate the depreciation schedule of an asset which cost '[30,000.00]' and is worth '[0.00]' at the end. Each year takes as much as the asset is used. The use of the years is [12,000.5], [15,000]. Over its whole life, the asset can be used [100,000].")]
    [TestCase("""{"cost":30000,"residual_value":0,"useful_life":13,"method":"units_of_production","months_in_first_year":12,"rounding":"cents","outputs":[1,2,3,4,5,6,7,8,9,10,11,12,13]}""", "The AI wants to calculate the depreciation schedule of an asset which cost '[30,000.00]' and is worth '[0.00]' at the end. Each year takes as much as the asset is used. There are [13] years, whose use begins with [1], [2], [3], [4], [5], [6], [7], [8], [9], [10], [11], [12]. Over its whole life, the asset can be used [91].")]
    public async Task AnAssetIsShownWithItsMethod(string argumentsJson, string expected)
    {
        var description = await DEPRECIATION_SCHEDULE.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [Test]
    public void TooManyDigitsAreRefusedHereAsWell() =>
        Assert.That(async () => await CALCULATE.DescribeCallAsync(Arguments("""{"expression":"pi","digits":101}"""), Context()), Throws.ArgumentException);

    [TestCase("""{"operation":"simplify","expression":"sin(x)^2 + cos(x)^2"}""", "The AI wants to simplify '[sin(x)^2 + cos(x)^2]'.")]
    [TestCase("""{"operation":"expand","expression":"(a + b)^3"}""", "The AI wants to expand '[(a + b)^3]'.")]
    [TestCase("""{"operation":"factor","expression":"x^2 - 1"}""", "The AI wants to factor '[x^2 - 1]'.")]
    [TestCase("""{"operation":"differentiate","expression":"x^2 * y","variable":"y"}""", "The AI wants to differentiate '[x^2 * y]' with respect to '[y]'.")]
    [TestCase("""{"operation":"differentiate","expression":"sin(x)","order":3}""", "The AI wants to differentiate '[sin(x)]' with respect to its only variable. The AI wants the derivative of order [3].")]
    [TestCase("""{"operation":"integrate","expression":"x^2","variable":"x","lower_bound":"0","upper_bound":"1"}""", "The AI wants to integrate '[x^2]' with respect to '[x]'. The integral is to run from '[0]' to '[1]'.")]
    [TestCase("""{"operation":"integrate","expression":"e^x"}""", "The AI wants to integrate '[e^x]' with respect to its only variable. The AI wants an antiderivative, without bounds.")]
    [TestCase("""{"operation":"limit","expression":"sin(x)/x","variable":"x","approach":"0"}""", "The AI wants the limit of '[sin(x)/x]' as '[x]' approaches '[0]'.")]
    [TestCase("""{"operation":"limit","expression":"1/x","approach":"0","direction":"left"}""", "The AI wants the limit of '[1/x]' as its only variable approaches '[0]'. The variable is to approach the point from the left, from smaller values.")]
    [TestCase("""{"operation":"limit","expression":"1/x","approach":"0","direction":"right"}""", "The AI wants the limit of '[1/x]' as its only variable approaches '[0]'. The variable is to approach the point from the right, from larger values.")]
    [TestCase("""{"operation":"solve","expression":"x^2 = 2","variable":"x"}""", "The AI wants to solve '[x^2 = 2]' for '[x]'.")]
    [TestCase("""{"operation":"solve","expression":"x^2 = 2"}""", "The AI wants to solve '[x^2 = 2]' for its only variable.")]
    [TestCase("""{"operation":"solve_system","expression":"x + y = 3 and x - y = 1","variables":["x","y"]}""", "The AI wants to solve the system of equations '[x + y = 3 and x - y = 1]' for '[x, y]'.")]
    [TestCase("""{"operation":"check_identity","expression":"sqrt(x^2) = x","domain":"real"}""", "The AI wants to prove or refute '[sqrt(x^2) = x]' for all real numbers.")]
    [TestCase("""{"operation":"check_identity","expression":"sqrt(x^2) = x","domain":"complex"}""", "The AI wants to prove or refute '[sqrt(x^2) = x]' for all complex numbers.")]
    public void EveryOperationIsNamedWithWhatChangesItsResult(string argumentsJson, string expected)
    {
        var description = ComputeSymbolicallyTool.DescribeRequest(ComputeSymbolicallyTool.ReadRequest(Arguments(argumentsJson)));

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [Test]
    public void AnArgumentWhichTheOperationDoesNotUseIsRefusedHereAsWell() =>
        Assert.That(async () => await COMPUTE_SYMBOLICALLY.DescribeCallAsync(Arguments("""{"operation":"simplify","expression":"x","variable":"x"}"""), Context()), Throws.ArgumentException);

    [TestCase("""{"operation":"add_vectors","vectors":[["1","2"],["1/3","x"],[0,1.5]]}""", "The AI wants to add the vectors [(1, 2)], [(1/3, x)], [(0, 1.5)].")]
    [TestCase("""{"operation":"subtract_vectors","vectors":[["1","2"],["3","4"]]}""", "The AI wants to subtract the vector '[(3, 4)]' from the vector '[(1, 2)]'.")]
    [TestCase("""{"operation":"scale_vector","vectors":[["1","2"]],"coefficients":["1/2"]}""", "The AI wants to multiply the vector '[(1, 2)]' by '[1/2]'.")]
    [TestCase("""{"operation":"linear_combination","vectors":[["1","2"],["3","4"]],"coefficients":["2","-1"]}""", "The AI wants to multiply the vectors [(1, 2)], [(3, 4)] by the numbers [2], [-1], in this order, and to add up the results.")]
    [TestCase("""{"operation":"dot","vectors":[["1","2"],["3","4"]]}""", "The AI wants to calculate the dot product of the vectors '[(1, 2)]' and '[(3, 4)]'.")]
    [TestCase("""{"operation":"cross","vectors":[["1","2","3"],["4","5","6"]]}""", "The AI wants to calculate the cross product of the vectors '[(1, 2, 3)]' and '[(4, 5, 6)]'.")]
    [TestCase("""{"operation":"norm","vectors":[["1","2"]]}""", "The AI wants to calculate the length of the vector '[(1, 2)]'.")]
    [TestCase("""{"operation":"norm","vectors":[["1","2"]],"norm_type":"manhattan"}""", "The AI wants to calculate the length of the vector '[(1, 2)]'. The AI wants to use the Manhattan norm, i.e., the sum of the absolute values of all entries.")]
    [TestCase("""{"operation":"normalize","vectors":[["1","2"]]}""", "The AI wants to scale the vector '[(1, 2)]' to a length of 1.")]
    [TestCase("""{"operation":"distance","vectors":[["1","2"],["3","4"]],"norm_type":"maximum"}""", "The AI wants to calculate the distance between the vectors '[(1, 2)]' and '[(3, 4)]'. The AI wants to use the maximum norm, i.e., the largest absolute value of all entries.")]
    [TestCase("""{"operation":"angle","vectors":[["1","2"],["3","4"]]}""", "The AI wants to calculate the angle between the vectors '[(1, 2)]' and '[(3, 4)]'.")]
    [TestCase("""{"operation":"project","vectors":[["1","2"],["3","4"]]}""", "The AI wants to project the vector '[(1, 2)]' onto the vector '[(3, 4)]'.")]
    public async Task EveryComputationWithVectorsNamesThemInTheirRoles(string argumentsJson, string expected)
    {
        var description = await LINEAR_ALGEBRA.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [TestCase("""{"operation":"add_matrices","vectors":[],"matrix":[["1","x"],[0,1.5]],"second_matrix":[["1/3","2"],["3","4"]]}""", "The AI wants to add the matrices '[[[1, x], [0, 1.5]]]' and '[[[1/3, 2], [3, 4]]]'.")]
    [TestCase("""{"operation":"subtract_matrices","vectors":[],"matrix":[["1"]],"second_matrix":[["2"]]}""", "The AI wants to subtract the matrix '[[[2]]]' from the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"scale_matrix","vectors":[],"matrix":[["1","2"]],"coefficients":["1/2"]}""", "The AI wants to multiply the matrix '[[[1, 2]]]' by '[1/2]'.")]
    [TestCase("""{"operation":"multiply_matrices","vectors":[],"matrix":[["1","2"]],"second_matrix":[["3"],["4"]]}""", "The AI wants to multiply the matrices '[[[1, 2]]]' and '[[[3], [4]]]', in this order.")]
    [TestCase("""{"operation":"multiply_matrix_by_vector","vectors":[["3","4"]],"matrix":[["1","2"]]}""", "The AI wants to multiply the matrix '[[[1, 2]]]' by the vector '[(3, 4)]'.")]
    [TestCase("""{"operation":"transpose","vectors":[],"matrix":[["1","2"]]}""", "The AI wants to swap the rows and columns of the matrix '[[[1, 2]]]'.")]
    [TestCase("""{"operation":"trace","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the trace of the matrix '[[[1]]]', i.e., the sum of its diagonal entries.")]
    [TestCase("""{"operation":"power","vectors":[],"matrix":[["1"]],"exponent":-3}""", "The AI wants to raise the matrix '[[[1]]]' to the power of '[-3]'.")]
    [TestCase("""{"operation":"determinant","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the determinant of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"inverse","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the inverse of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"rref","vectors":[],"matrix":[["1"]]}""", "The AI wants to bring the matrix '[[[1]]]' into its reduced row echelon form.")]
    [TestCase("""{"operation":"rank","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the rank of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"null_space","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the null space of the matrix '[[[1]]]', i.e., all vectors which it turns into zero.")]
    [TestCase("""{"operation":"solve_linear_system","vectors":[["5","1"]],"matrix":[["2","3"],["1","-1"]]}""", "The AI wants to solve the system of linear equations with the coefficients '[[[2, 3], [1, -1]]]' and the right side '[(5, 1)]'.")]
    [TestCase("""{"operation":"characteristic_polynomial","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the characteristic polynomial of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"eigenvalues","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the eigenvalues of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"eigenvectors","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the eigenvectors of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"svd","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the singular value decomposition of the matrix '[[[1]]]'.")]
    [TestCase("""{"operation":"condition_number","vectors":[],"matrix":[["1"]]}""", "The AI wants to calculate the condition number of the matrix '[[[1]]]', i.e., how strongly errors in its entries can grow.")]
    [TestCase("""{"operation":"least_squares","vectors":[["3"]],"matrix":[["1"]]}""", "The AI wants to solve the system of linear equations with the coefficients '[[[1]]]' and the right side '[(3)]' as closely as possible, using the method of least squares.")]
    public async Task EveryComputationWithMatricesNamesThemInTheirRoles(string argumentsJson, string expected)
    {
        var description = await LINEAR_ALGEBRA.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [TestCase("""{"operation":"dot","vectors":[["1","2"],["3"]]}""")]
    [TestCase("""{"operation":"determinant","vectors":[],"matrix":[["1","2"]]}""")]
    [TestCase("""{"operation":"inverse","vectors":[]}""")]
    public void VectorsAndMatricesWhichDoNotFitAreRefusedHereAsWell(string argumentsJson) =>
        Assert.That(async () => await LINEAR_ALGEBRA.DescribeCallAsync(Arguments(argumentsJson), Context()), Throws.ArgumentException);

    [Test]
    public async Task LookingUpAFormulaNamesWhatTheModelLooksFor()
    {
        var description = await LOOK_UP_FORMULA.DescribeCallAsync(Arguments("""{"query":"monthly payment of a loan"}"""), Context());

        Assert.That(Show(description), Is.EqualTo("The AI wants to look up '[monthly payment of a loan]' in the formula book."));
    }

    [Test]
    public void AQueryWhichIsTooLongIsRefusedHereAsWell() =>
        Assert.That(async () => await LOOK_UP_FORMULA.DescribeCallAsync(Arguments($$"""{"query":"{{new string('a', 1_001)}}"}"""), Context()), Throws.ArgumentException);
}