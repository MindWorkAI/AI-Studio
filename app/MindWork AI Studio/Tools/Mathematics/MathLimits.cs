namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The limits of the Mathematics tools, in one place.
/// </summary>
/// <remarks>
/// AI Studio also runs on a Raspberry Pi, and AngouriMath cannot stop every computation midway. The
/// limits keep a single call from taking the device: they bound what is read, what is computed
/// exactly, and what goes back to the model. "Mathematics" in documentation/Tools.md lists them.
/// </remarks>
public static class MathLimits
{
    /// <summary>
    /// The longest expression read, in characters.
    /// </summary>
    /// <remarks>
    /// It also bounds how deeply an expression can nest: 1,000 levels of parentheses at most, which
    /// the stack of a computation holds, see MathComputationService.
    /// </remarks>
    public const int MAX_EXPRESSION_LENGTH = 2_000;

    /// <summary>
    /// The longest result returned, in characters, for each form of it.
    /// </summary>
    public const int MAX_RESULT_LENGTH = 20_000;

    /// <summary>
    /// The most digits an exact number may have while it is computed.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes an exact power or factorial in full and checks no cancellation meanwhile,
    /// so MathGuards refuses one which would grow beyond this, before it starts.
    /// </remarks>
    public const int MAX_EXACT_DIGITS = 20_000;

    /// <summary>
    /// The most digits before the point which the value of a power such as e^1000000 may have, or zeros after it.
    /// </summary>
    /// <remarks>
    /// AngouriMath writes them all out: on a Mac, e^1000000 takes it a second, and e^10000000 more than twenty. The checks of a result, which
    /// need many values, make do with MAX_EXACT_DIGITS.
    /// </remarks>
    public const int MAX_POWER_DIGITS = 500_000;

    /// <summary>
    /// The largest exponent of a sum which may be expanded.
    /// </summary>
    /// <remarks>
    /// (x + y)^200 expands in a few milliseconds into about 13,000 characters, while (x + y)^500 runs
    /// on without checking for cancellation.
    /// </remarks>
    public const int MAX_EXPANSION_EXPONENT = 200;

    /// <summary>
    /// The most significant digits a decimal result may have.
    /// </summary>
    public const int MAX_DIGITS = 100;

    /// <summary>
    /// The highest order n of polygamma(n, x) which is computed.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes polygamma without checking its cancellation token, and its time grows with the
    /// order: on a Mac, with 100 digits, order 100 takes 0.5 seconds at most, since NumericEvaluator computes
    /// it once more when AngouriMath takes its value for an integer. Without that, order 1,000 takes up to
    /// 1.5 seconds, and order 3,000 over 2 seconds. A derivative of order 10 of digamma is polygamma(10, x).
    /// </remarks>
    public const int MAX_POLYGAMMA_ORDER = 100;

    /// <summary>
    /// The largest absolute value of z in the incomplete gamma function gamma(a, z) which is computed.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes gamma(a, z) without checking its cancellation token, and its time grows with z, the
    /// more so for a parameter a which is negative or not real. Within the limits of z and a, it takes
    /// 0.5 seconds at most on a Mac, with 100 digits, as for gamma(-1/2, 1000), while gamma(-199/2, 100)
    /// takes 2 seconds, gamma(-14 + 14*i, 1000) 1.3 seconds, gamma(i, 2000) 3 seconds, and
    /// gamma(10000, 10000) longer than the time budget.
    /// </remarks>
    public const int MAX_INCOMPLETE_GAMMA_ARGUMENT = 1_000;

    /// <summary>
    /// The smallest parameter a of gamma(a, z) which is computed; a has to be real.
    /// </summary>
    public const int MIN_INCOMPLETE_GAMMA_PARAMETER = -20;

    /// <summary>
    /// The largest parameter a of gamma(a, z) which is computed; a has to be real.
    /// </summary>
    public const int MAX_INCOMPLETE_GAMMA_PARAMETER = 200;

    /// <summary>
    /// The most points at which RationalIdentity computes a polynomial to prove that it is zero.
    /// </summary>
    public const int MAX_IDENTITY_POINTS = 2_000;

    /// <summary>
    /// The most digits RationalIdentity computes for one proof, over all of its points.
    /// </summary>
    /// <remarks>
    /// On a Mac, the proof takes 0.9 seconds at most within this limit, as for (x + 1)^1800 = (1 + x)^1800.
    /// Without it, a sum of a hundred powers such as x^1000 takes 6 seconds, though it needs 1,101 points only.
    /// </remarks>
    public const int MAX_IDENTITY_DIGITS = 20_000_000;

    /// <summary>
    /// The most digits RationalIdentity computes over all proofs of one call.
    /// </summary>
    /// <remarks>
    /// It bounds a result with many parts, such as a vector with a hundred entries, each of which takes a proof of its
    /// own. On a Mac, that many digits take about 2.7 seconds at most, namely in three proofs such as that of
    /// (x + 1)^1800, but many small proofs far less: 58 million digits in 0.3 seconds.
    /// </remarks>
    public const int MAX_IDENTITY_DIGITS_PER_CALL = 60_000_000;

    /// <summary>
    /// The largest expressions which the rules of AngouriMath compare, in nodes, over all proofs of one call.
    /// </summary>
    /// <remarks>
    /// The time goes into the twelve points at which AngouriMath looks for a counterexample first, and grows with the
    /// size: on a Mac, 1,000 nodes take 0.7 seconds at most, and 3,800 nodes 2.6 seconds. Beyond about 450 nodes, the
    /// steps of a call hardly ever suffice for a proof anyway.
    /// </remarks>
    public const int MAX_IDENTITY_PROOF_NODES = 1_000;

    /// <summary>
    /// The most steps the rules of AngouriMath take, over all proofs of one call.
    /// </summary>
    /// <remarks>
    /// Steps instead of a time, so that the same question gets the same answer on every computer. Common identities take
    /// 200 steps at most. Where there is no proof, all steps are spent: at 1,000 nodes, 5,000 of them take 0.7 seconds
    /// on a Mac, 20,000 of them 2.7 seconds, and 50,000 of them 8.3 seconds.
    /// </remarks>
    public const int MAX_IDENTITY_PROOF_STEPS = 5_000;

    /// <summary>
    /// The largest equations which are checked by inserting their solutions, in nodes, over all solutions of one call. The first solution is always checked.
    /// </summary>
    /// <remarks>
    /// Common equations have a few solutions and take a few hundred nodes. The limit is for a product of a hundred
    /// factors: with 80 of them, such as sin(x) - 2*a, the check would take 32 seconds on a Mac.
    /// </remarks>
    public const int MAX_CHECKED_SOLUTION_NODES = 20_000;

    /// <summary>
    /// The largest expressions which are compared by their values, in nodes, over all proofs of one call. The first proof always takes place.
    /// </summary>
    /// <remarks>
    /// It bounds an equation with many solutions, each of which takes a proof of its own. The largest expression a
    /// tool reads has about this many nodes and takes 1.4 seconds on a Mac. Without the limit, an equation with 80
    /// solutions such as sqrt(2*a) takes 22 seconds.
    /// </remarks>
    public const int MAX_IDENTITY_COMPARED_NODES = 4_000;

    /// <summary>
    /// How many nodes a comparison counts for at least, since evaluating small expressions takes time as well.
    /// </summary>
    public const int MIN_IDENTITY_COMPARED_NODES = 400;

    /// <summary>
    /// The largest difference of two expressions which is simplified to prove that it is 0, in nodes.
    /// </summary>
    /// <remarks>
    /// AngouriMath bounds this simplification by nothing. Common differences have fewer than 50 nodes and take less than
    /// 0.1 seconds on a Mac.
    /// </remarks>
    public const int MAX_IDENTITY_SIMPLIFICATION_NODES = 500;

    /// <summary>
    /// The most different denominators with variables such a difference may have.
    /// </summary>
    /// <remarks>
    /// They drive the time far more than the size does, since AngouriMath brings them together: with 8 denominators,
    /// 800 nodes take 1.3 seconds at most on a Mac, but with 24 of them, 359 nodes take 6.7 seconds.
    /// </remarks>
    public const int MAX_IDENTITY_SIMPLIFICATION_DENOMINATORS = 8;

    /// <summary>
    /// The most entries a vector may have.
    /// </summary>
    public const int MAX_VECTOR_LENGTH = 100;

    /// <summary>
    /// The most vectors one call takes.
    /// </summary>
    public const int MAX_VECTORS = 20;

    /// <summary>
    /// The longest vectors and coefficients read in one call, in characters over all of their entries.
    /// </summary>
    public const int MAX_VECTOR_INPUT_LENGTH = 20_000;

    /// <summary>
    /// The most entries of a result which the model reads with all of their digits, when the chat can store it.
    /// </summary>
    /// <remarks>
    /// A model copies long lists of long numbers with mistakes, and they take much of its context. It therefore reads a
    /// longer result rounded and names it by its ID, see CalculationResultStore.
    /// </remarks>
    public const int MAX_ENTRIES_SHOWN_IN_FULL = 25;

    /// <summary>
    /// How many significant digits the entries of such a longer result have.
    /// </summary>
    public const int ROUNDED_DIGITS = 4;

    /// <summary>
    /// The most entries of a stored result which the model reads rounded. It reads those of a larger one with read_result.
    /// </summary>
    /// <remarks>
    /// This is as many as the largest matrix has with which the tools compute exactly.
    /// </remarks>
    public const int MAX_ENTRIES_SHOWN_ROUNDED = MAX_NUMBER_MATRIX_SIZE * MAX_NUMBER_MATRIX_SIZE;

    /// <summary>
    /// The largest result with vectors which is computed, before it is simplified, see ExpressionSize.
    /// </summary>
    /// <remarks>
    /// A vector with 100 fractions stays far below it. Normalizing 100 variables would take 60,300, and its result would
    /// have more characters than MAX_RESULT_LENGTH anyway. With it and the limits below, nearly every result measured took
    /// less than 3 seconds on a Mac, and the slowest one, with entries such as 1/10^600 next to roots, 3.5 seconds.
    /// </remarks>
    public const int MAX_VECTOR_RESULT_SIZE = 5_000;

    /// <summary>
    /// The largest expression with variables which is simplified within a result, see ResultSimplifier and ExpressionSize.
    /// </summary>
    /// <remarks>
    /// AngouriMath bounds this simplification by nothing, and it takes far more of the time than any proof does: up to
    /// a second for 100 nodes on a Mac. Without this limit, projecting twelve entries with roots took 11.5 seconds.
    /// </remarks>
    public const int MAX_RESULT_SIMPLIFICATION_SIZE = 60;

    /// <summary>
    /// The size of all expressions with variables which are simplified within one call, see ExpressionSize.
    /// </summary>
    public const int MAX_RESULT_SIMPLIFICATION_TOTAL = 600;

    /// <summary>
    /// The largest expression without variables which is simplified as a whole within a result, see ExpressionSize.
    /// </summary>
    /// <remarks>
    /// The cosine of two vectors with a hundred sines and logarithms has about 1,800 nodes, and simplifying it took
    /// 6.5 seconds on a Mac.
    /// </remarks>
    public const int MAX_RESULT_NUMBER_SIMPLIFICATION_SIZE = 300;

    /// <summary>
    /// The size of all expressions without variables which are simplified within one call, see ExpressionSize.
    /// </summary>
    public const int MAX_RESULT_NUMBER_SIMPLIFICATION_TOTAL = 5_000;

    /// <summary>
    /// The size a simplified expression counts for at least, since a small one takes time as well.
    /// </summary>
    public const int MIN_RESULT_SIMPLIFICATION_SIZE = 20;

    /// <summary>
    /// The most rows and columns of a matrix whose entries are all fractions, see MatrixAlgebra.
    /// </summary>
    public const int MAX_NUMBER_MATRIX_SIZE = 20;

    /// <summary>
    /// The most rows and columns of a matrix without variables which has a root or a value such as pi among its entries.
    /// </summary>
    public const int MAX_ROOT_MATRIX_SIZE = 10;

    /// <summary>
    /// The most rows and columns of a matrix with variables.
    /// </summary>
    public const int MAX_VARIABLE_MATRIX_SIZE = 10;

    /// <summary>
    /// The most rows and columns of a square matrix which is computed with floating-point numbers instead, see RustService.ComputeWithMatrixAsync.
    /// </summary>
    /// <remarks>
    /// The runtime computes one matrix after the other, nothing can interrupt it, and it knows this limit as well, see MAX_ROWS in
    /// runtime/src/mathematics/linear_algebra.rs. The eigenvectors of so large a matrix take 4 to 6 seconds on a Mac, and probably half a
    /// minute on a Raspberry Pi.
    /// </remarks>
    public const int MAX_NUMERICAL_MATRIX_SIZE = 1_500;

    /// <summary>
    /// The most entries of a matrix with any number of rows and columns which is computed with floating-point numbers, such as measured values with a row for each point in time.
    /// </summary>
    /// <remarks>
    /// The runtime knows this limit as well, see MAX_ENTRIES in runtime/src/mathematics/linear_algebra.rs. A square matrix takes the
    /// longest, so this limit bounds the time, too.
    /// </remarks>
    public const int MAX_NUMERICAL_MATRIX_ENTRIES = MAX_NUMERICAL_MATRIX_SIZE * MAX_NUMERICAL_MATRIX_SIZE;

    /// <summary>
    /// The largest exponent of a power of a matrix, and with a minus sign the smallest one. What the power may cost is limited by its digits, see MAX_MATRIX_DIGITS.
    /// </summary>
    public const int MAX_MATRIX_EXPONENT = 1_000;

    /// <summary>
    /// The longest matrices, vectors, and coefficients which the model writes out in one call with a matrix, in characters over all of their entries.
    /// </summary>
    public const int MAX_MATRIX_INPUT_LENGTH = 20_000;

    /// <summary>
    /// The longest matrix and vector which the model writes out for a computation with floating-point numbers, in characters over all of their entries.
    /// </summary>
    /// <remarks>
    /// This takes 100 rows and columns with entries of 20 characters. Those of them which are formulas have the limit of a smaller
    /// matrix all the same, MAX_MATRIX_INPUT_LENGTH, since computing them takes the time.
    /// </remarks>
    public const int MAX_NUMERICAL_INPUT_LENGTH = 200_000;

    /// <summary>
    /// The longest stored results read for an exact computation with a matrix, in characters over all of their entries. One which is used twice counts twice.
    /// </summary>
    /// <remarks>
    /// The model does not write them, and reading them takes milliseconds: what costs the time are the digits of the result, see
    /// MAX_MATRIX_DIGITS. The inverse of 20 rows of fractions has 70,000 characters, and its square 139,000, so the square can be
    /// multiplied by itself once more.
    /// </remarks>
    public const int MAX_STORED_INPUT_LENGTH = 300_000;

    /// <summary>
    /// The largest result with matrices, see ExpressionSize.
    /// </summary>
    /// <remarks>
    /// Checking the result takes the time, not computing it. On a Mac, all of it takes 1.4 seconds for the inverse of 10 rows with a
    /// single variable everywhere, whose size is 21,100, and 1.7 seconds for that of 10 rows with pi, whose size is 11,300. The
    /// slowest results within the limits hold values such as sin(1) which cancel each other, and take up to 6 seconds.
    /// </remarks>
    public const int MAX_MATRIX_RESULT_SIZE = 25_000;

    /// <summary>
    /// The longest result with matrices, in characters over all of its entries.
    /// </summary>
    /// <remarks>
    /// A model never reads so much: a long result goes into a file, and stays below 1 MB there.
    /// </remarks>
    public const int MAX_MATRIX_RESULT_LENGTH = 500_000;

    /// <summary>
    /// The most entries which the check of a power compares over all of its steps. Beyond that, it looks at a few entries of each step.
    /// </summary>
    public const int MAX_MATRIX_COMPARISONS = 400;

    /// <summary>
    /// The most products of single terms which one call computes with matrices and systems, see ExactRing. A product of long numbers counts several times.
    /// </summary>
    /// <remarks>
    /// Numbers need few of them: solving 20 equations with fractions takes about 10,000, and inverting 20 rows of integers with 240 digits
    /// 630,000. With variables, their number grows with that of the terms: on a Mac, inverting a matrix of 5 rows with 25 different
    /// variables takes 62 milliseconds, and one of 6 rows with 36 variables 3.1 million products, for a result far too long. All steps
    /// together take about 1.8 seconds.
    /// </remarks>
    public const int MAX_MATRIX_STEPS = 1_000_000;

    /// <summary>
    /// The most digits which the numbers of a computation with matrices may get, see MatrixElimination.
    /// </summary>
    /// <remarks>
    /// The digits of the result cost the time, not the length of the entries: on a Mac, inverting 20 rows of integers with
    /// 250 digits, whose determinant has 5,000, takes 1.9 seconds, and with 500 digits 5.9.
    /// </remarks>
    public const int MAX_MATRIX_DIGITS = 5_000;

    /// <summary>
    /// The most work for proving a characteristic polynomial, see DeterminantCheck: the fourth power of the number of rows times the digits of its longest number.
    /// </summary>
    /// <remarks>
    /// Beyond it, the polynomial is compared at a few points only. On a Mac, the proof takes about a second at this limit, as for 20 rows of
    /// fractions with two digits, or of integers with 40.
    /// </remarks>
    public const int MAX_POLYNOMIAL_PROOF_WORK = 140_000_000;

    /// <summary>
    /// The most digits a characteristic polynomial may have until AngouriMath looks for its factors, see PolynomialFactors.
    /// </summary>
    /// <remarks>
    /// Beyond it, the polynomial stays whole, unless one of its roots occurs several times. On a Mac, a product of degree 20 with 4,000
    /// digits takes up to a second, but some with 8,000 take more than six.
    /// </remarks>
    public const int MAX_FACTORED_DIGITS = 5_000;

    /// <summary>
    /// The highest degree of a polynomial whose roots get decimals, see PolynomialRootFinder.
    /// </summary>
    /// <remarks>
    /// On a Mac, the roots of x^100 - x - 1 take 0.35 seconds. The polynomial of a matrix with numbers has at most degree 20.
    /// </remarks>
    public const int MAX_ROOT_DEGREE = 100;

    /// <summary>
    /// The most work for the roots of all polynomials of a call, see PolynomialRootFinder: each step of each root counts the degree, and with more digits three or six times.
    /// </summary>
    /// <remarks>
    /// On a Mac, this takes about 1.3 seconds. The polynomials of degree 100 measured take a quarter to a third of it, and 20 roots within a circle of the
    /// radius 10^-10, which need 400 digits, three quarters. The 80 roots of (x - 1) * (x - 2) * ... * (x - 80) exceed it.
    /// </remarks>
    public const int MAX_ROOT_WORK = 250_000;

    /// <summary>
    /// The largest exponent of a power within an entry of a matrix, see ExactReader.
    /// </summary>
    public const int MAX_MATRIX_ENTRY_EXPONENT = 10_000;

    /// <summary>
    /// The most products of powers of the unknowns which an elimination with polynomial equations has a column for, see SystemElimination.
    /// </summary>
    /// <remarks>
    /// Where more would be needed, the tool cannot tell whether there are solutions. With this limit and those for the steps and the digits,
    /// no system measured took more than four seconds on a Mac. Two equations with all products of degree 5 and numbers of one digit
    /// take 2.6 of them.
    /// </remarks>
    public const int MAX_SYSTEM_MATRIX_SIZE = 300;

    /// <summary>
    /// The most cases of a system of equations which are looked at, see PolynomialSystemSolver.
    /// </summary>
    /// <remarks>
    /// Each factor of an equation leads to further cases, so seven equations such as x^2 = 1, which have 128 solutions, have too many. On a Mac,
    /// the tool notices this after 0.4 seconds. An answer with so many solutions would be far too long in any case.
    /// </remarks>
    public const int MAX_SYSTEM_CASES = 500;

    /// <summary>
    /// The most steps with which the tool looks for the unknowns once the functions of a system have values, see FunctionSystemSolver.
    /// </summary>
    /// <remarks>
    /// The 27 solutions of x^3 = x, y^3 = y, z^3 = z, and sqrt(x + 4) + sqrt(y + 4) + sqrt(z + 4) = sqrt(u) take more than 200 steps and, on a Mac,
    /// less than a second.
    /// </remarks>
    public const int MAX_SYSTEM_FUNCTION_STEPS = 500;

    /// <summary>
    /// The largest equation with functions which the tool solves for an unknown of a system, and the largest of its values, by ExpressionSize.
    /// </summary>
    /// <remarks>
    /// Where sin(a - x) and cos(b + 2 * x) occur together, each value takes up to 10,000 numbers, variables, and operations. No answer has room for it,
    /// and to put it into the other equations takes minutes.
    /// </remarks>
    public const int MAX_SYSTEM_FUNCTION_SIZE = 300;

    /// <summary>
    /// How many parts of such an equation may contain its unknown, counting each number, variable, and operation with everything below it.
    /// </summary>
    /// <remarks>
    /// The other parts are numbers, however long, which cost nothing. Of 550 equations measured, AngouriMath solved 415, all but one of them below
    /// this size and each within 0.1 seconds on a Mac. It gave up on the larger ones, but only after up to 7 seconds.
    /// </remarks>
    public const int MAX_SYSTEM_UNKNOWN_SIZE = 25;

    /// <summary>
    /// The most different values of one call which only hundreds of digits tell from rounding, see DoubtfulValues.
    /// </summary>
    /// <remarks>
    /// On a Mac, each of them takes 40 to 100 milliseconds.
    /// </remarks>
    public const int MAX_DOUBTFUL_VALUES = 25;

    /// <summary>
    /// The most payments which the search for interest rates discounts, over all rates it tries, see InterestRateSearch.
    /// </summary>
    /// <remarks>
    /// 1,200 payments take 90,000 for a loan, 170,000 for random dates and amounts, and 290,000 when every payment has another sign than the one before, all
    /// of it within 20 milliseconds on a Mac. Only payments which were made up for it come close to the limit, such as those with ten rates from 1% to 10%.
    /// The search then takes up to 1.3 seconds and says that it did not look everywhere.
    /// </remarks>
    public const long MAX_RATE_SEARCH_WORK = 20_000_000;

    /// <summary>
    /// The most payments of one computation, each of the repeated ones counted: a hundred years of monthly payments.
    /// </summary>
    public const int MAX_PAYMENTS = 1_200;

    /// <summary>
    /// The longest useful life of an asset in years. For comparison: the 2% per year which section 7 (4) of the German income tax law sets for many buildings are 50 years.
    /// </summary>
    public const int MAX_USEFUL_LIFE = 100;

    /// <summary>
    /// The largest amount of money, as a power of ten: a quadrillion, so that every sum of MAX_PAYMENTS amounts leaves room for the cents among the digits which are returned.
    /// </summary>
    public const int MAX_AMOUNT_EXPONENT = 15;

    /// <summary>
    /// The most decimal places of an amount of money. A tool returns up to MAX_DIGITS digits, but nobody needs more of an amount.
    /// </summary>
    public const int MAX_AMOUNT_DECIMALS = 30;
}