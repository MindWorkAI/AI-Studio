using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics;

[TestFixture]
public sealed class CalculateToolTests
{
    private static JsonObject Calculate(string expression, int digits = 20) => CalculateTool.Calculate(expression, digits, CancellationToken.None);

    private static string Refusal(string expression) => Assert.Throws<MathComputationException>(() => Calculate(expression))!.Message;

    private static string Text(JsonObject result, string property) => result[property]!.GetValue<string>();

    private static double RelativeError(JsonObject result, string expected)
    {
        var reference = EDecimal.FromString(expected);
        return EDecimal.FromString(Text(result, "decimal")).Subtract(reference).Abs().Divide(reference.Abs(), EContext.ForPrecision(20)).ToDouble();
    }

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [Test]
    public void KeepsAFractionExact()
    {
        var result = Calculate("547 / 57576");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["expression"]!.GetValue<string>(), Is.EqualTo("547 / 57576"), "The expression reads as written; its value is the fraction.");
            Assert.That(result["exact"]!.GetValue<string>(), Is.EqualTo("547/57576"));
            Assert.That(result["exact_latex"]!.GetValue<string>(), Is.EqualTo(@"\frac{547}{57576}"));
            Assert.That(result["decimal"]!.GetValue<string>(), Is.EqualTo("0.0095004863137418368765"));
            Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(20));
            Assert.That(result["approximate"]!.GetValue<bool>(), Is.False);
            Assert.That(result.ContainsKey("estimated_error"), Is.False);
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    [Test]
    public void GivesAnIrrationalValueWithAllDigitsAskedFor()
    {
        var root = Calculate("sqrt(2)", 30);
        var power = Calculate("pi^4/15", 60);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(root["decimal"]!.GetValue<string>(), Is.EqualTo("1.41421356237309504880168872421"));
            Assert.That(root.ContainsKey("exact"), Is.False);
            Assert.That(power["decimal"]!.GetValue<string>(), Is.EqualTo("6.49393940226682914909602217924700741664850571151236144609786"), "Without guard digits, the last digits would be off.");
            Assert.That(power["digits"]!.GetValue<int>(), Is.EqualTo(60));
        }
    }

    [Test]
    public void DoesNotTakeANumberCloseToAnIntegerForIt()
    {
        // e^(pi*sqrt(163)) is 262537412640768743.99999999999925...
        var result = Calculate("e^(pi*sqrt(163))", 30);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ContainsKey("exact"), Is.False);
            Assert.That(result["decimal"]!.GetValue<string>(), Is.EqualTo("262537412640768743.999999999999"));
        }
    }

    [Test]
    public void GivesComplexAndInfiniteValues()
    {
        var root = Calculate("sqrt(-4)");
        var logarithm = Calculate("ln(0)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(root["decimal"]!.GetValue<string>(), Is.EqualTo("2i"));
            Assert.That(root.ContainsKey("exact"), Is.True);
            Assert.That(logarithm["decimal"]!.GetValue<string>(), Is.EqualTo("-oo"));
            Assert.That(logarithm["digits"]!.GetValue<int>(), Is.Zero);
            Assert.That(logarithm["issues"]![0]!.GetValue<string>(), Is.EqualTo("The value is infinite."));
        }
    }

    [Test]
    public void ReadsEveryDecimalLiteralAsItsFraction()
    {
        // AngouriMath alone reads 6.62607015e-34 as an inexact decimal and 1e-60 as 0, see AngouriMathBehaviorTests.DowncastingWhileParsingLosesTinyLiterals:
        var planck = Calculate("6.62607015e-34");
        var tiny = Calculate("1e-60");
        var equation = Calculate("1 + 1e-40 = 1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(planck, "exact"), Is.EqualTo("132521403/200000000000000000000000000000000000000000"));
            Assert.That(Text(planck, "decimal"), Is.EqualTo("6.62607015e-34"));
            Assert.That(Text(tiny, "exact"), Is.EqualTo("1/1" + new string('0', 60)));
            Assert.That(equation["exactly_equal"]!.GetValue<bool>(), Is.False, "Simplifying would drop an inexact 1e-40 from the sum.");
            Assert.That(equation["numerically_equal"]!.GetValue<bool>(), Is.True, "Both sides agree in the 20 digits compared.");
        }
    }

    [Test]
    public void KeepsTheDigitsOfTinyValues()
    {
        // Each of these came out as 0 while AngouriMath downcast, see AngouriMathBehaviorTests.DowncastingTurnsTinyValuesIntoZero:
        var photon = Calculate("6.62607015e-34 * 299792458 / 500e-9");
        var thermal = Calculate("1.380649e-23 * 300");
        var exponential = Calculate("e^(-100)");
        var tinier = Calculate("exp(-1000)");
        var fraction = Calculate("21/10^50 * pi");
        var sum = Calculate("21/10^50 + 1e-60");
        var exactFraction = Calculate("1/10^200");
        var integral = Calculate("integral(1e-30*x, x, 0, 1)");
        var quotient = Calculate("pi/10^200");
        var simplifiedToZero = Calculate("1e-2000 * pi");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RelativeError(quotient, "3.14159265358979323846264e-200"), Is.LessThan(1e-19), "Up to version 2.6.0, AngouriMath rounded a quotient to decimal places, so the precision grows until the value shows.");
            Assert.That(simplifiedToZero.ContainsKey("exact"), Is.False, "AngouriMath simplifies the value to 0, see AngouriMathBehaviorTests.DowncastingWhileParsingLosesTinyLiterals.");
            Assert.That(RelativeError(simplifiedToZero, "3.14159265358979323846264e-2000"), Is.LessThan(1e-19));
            Assert.That(Text(photon, "decimal"), Is.EqualTo("3.9728917142978574e-19"));
            Assert.That(Text(thermal, "decimal"), Is.EqualTo("4.141947e-21"));
            Assert.That(RelativeError(exponential, "3.72007597602083596295969580386e-44"), Is.LessThan(1e-19));
            Assert.That(RelativeError(tinier, "5.07595889754945676529180947957e-435"), Is.LessThan(1e-19));
            Assert.That(RelativeError(fraction, "6.5973445725385658007715511049e-49"), Is.LessThan(1e-19), "The fraction is rounded to decimal places unless the precision grows by its leading zeros.");
            Assert.That(Text(sum, "decimal"), Is.EqualTo("2.10000000001e-49"));
            Assert.That(Text(exactFraction, "exact"), Is.EqualTo("1/1" + new string('0', 200)));
            Assert.That(Text(exactFraction, "decimal"), Is.EqualTo("1e-200"));
            Assert.That(RelativeError(integral, "5e-31"), Is.LessThan(1e-13));
            foreach (var result in new[] { photon, thermal, exponential, tinier, fraction, sum, exactFraction })
                Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(20));
        }
    }

    [Test]
    public void SaysWhenAZeroMayBeATinyValue()
    {
        // Simplifying gives 0, but the fraction 1e-2000 needs more digits than NumericEvaluator.MAX_PRECISION for a numerical check:
        var result = Calculate("1e-2000 * pi - 1e-2000 * pi");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "decimal"), Is.EqualTo("0"));
            Assert.That(result["digits"]!.GetValue<int>(), Is.Zero);
            Assert.That(result["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Has.Some.StartsWith("The value evaluates to 0 with ").And.Some.Contains("cannot show that it is exactly 0"));
        }
    }

    [Test]
    public void DoesNotReportARoundedValueAsExact()
    {
        // AngouriMath takes values below 1e-16 for 0 while it simplifies, and values with more digits than it computes with for integers.
        // The references are those of Python's decimal module:
        using (Assert.EnterMultipleScope())
        {
            foreach (var (expression, reference) in new[]
                     {
                         ("1 + arccos(10^12/sqrt(10^24+1))", "1.0000000000009999999999999999999999996666666666667"),
                         ("arccos(10^12/sqrt(10^24+1))", "9.9999999999999999999999966666666666666666666666687e-13"),
                         ("2 + sin(1/10^20)", "2.00000000000000000001"),
                         ("sin(1/10^60)", "1e-60"),
                         ("polygamma(100, 1/3)", "-1.4429470060440445084593779236099267079621226146708e+206"),
                     })
            {
                var result = Calculate(expression, 30);
                Assert.That(result.ContainsKey("exact"), Is.False, expression);
                Assert.That(RelativeError(result, reference), Is.LessThan(Math.Pow(10, 1 - result["digits"]!.GetValue<int>())), $"Every digit reported for {expression} is right.");
                Assert.That(result["digits"]!.GetValue<int>(), Is.GreaterThanOrEqualTo(20), expression);
            }
        }
    }

    [Test]
    public void KeepsAllDigitsOfTheInverseTrigonometricFunctions()
    {
        // Computed by AngouriMath alone, the first two have no value at some precisions, and the others lose half of their digits.
        // The references are those of Python's decimal module:
        using (Assert.EnterMultipleScope())
        {
            foreach (var (expression, reference) in new[]
                     {
                         ("arccos(sqrt(171/2458))", "1.303879298130277465341396898673575238412092243182388527413095517921990355422134277420934899432937477"),
                         ("arccos(sqrt(392/2414))", "1.156034935977957906422841158845931648039490771661420376278327154848675870239380129641301262565422756"),
                         ("arccos(sqrt(417/2849))", "1.178209635436988808882782554718202532177457823560795625450775171593546787891240648021687622827159889"),
                         ("arccos(-sqrt(731/1427))", "2.368459209927653803114927199260996600663437105553597540118839161921656834208788015667066468922987383"),
                         ("arcsin(sqrt(731/1427))", "0.7976628831327571838836055076212451585648524058660446296313668657677486310656835163530490562519288486"),
                         ("arcsec(1/sqrt(671/1844))", "0.9232552850141903271654433730797197852808919435305786287575031963317155816796583052079673054039677581"),
                         ("arccosec(-1/sqrt(262/2826))", "-0.3093967266706370556839867762058673999867077066623784195954621547979322506298920149878377706271366985"),
                     })
                foreach (var digits in new[] { 15, 20, 30, 40, 90 })
                {
                    var result = Calculate(expression, digits);
                    Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(digits), $"{expression} at {digits} digits");
                    Assert.That(Text(result, "decimal"), Does.Not.Contain("i"), $"{expression} at {digits} digits has no imaginary part.");
                    Assert.That(RelativeError(result, reference), Is.LessThan(Math.Pow(10, 1 - digits)), $"{expression} at {digits} digits");
                }
        }
    }

    [Test]
    public void LeavesTheOtherValuesOfTheInverseTrigonometricFunctionsAlone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(Calculate("arccos(1)"), "exact"), Is.EqualTo("0"));
            Assert.That(Text(Calculate("arccos(-1)"), "decimal"), Is.EqualTo("3.1415926535897932385"));
            Assert.That(Text(Calculate("arcsin(1)"), "decimal"), Is.EqualTo("1.5707963267948966192"));
            Assert.That(Text(Calculate("cos(arcsec(3))"), "exact"), Is.EqualTo("1/3"));
            Assert.That(Text(Calculate("arccos(2)"), "decimal"), Is.EqualTo("1.3169578969248167086i"), "Beyond 1, the value is complex.");
            Assert.That(Refusal("arcsec(0)"), Does.Contain("has no value"));
        }
    }

    [Test]
    public void StillReportsWhatIsExact()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var (expression, exact) in new[] { ("e^(i*pi) + 1", "0"), ("sin(pi)", "0"), ("sin(pi/6)", "1/2"), ("sqrt(2)^2", "2"), ("ln(e^3)", "3"), ("sin(1)^2 + cos(1)^2", "1"), ("(1+i)^2 / 2", "i"), ("arccos(1)", "0"), ("(-8)^(1/3)", "-2"), ("(-8)^(2/3)", "4"), ("(-8)^(1/3) + i", "-2 + i"), ("1/10^2000 - 1/10^2000", "0") })
            {
                var result = Calculate(expression, 40);
                Assert.That(result.ContainsKey("exact"), Is.True, expression);
                Assert.That(result["exact"]?.GetValue<string>(), Is.EqualTo(exact), expression);
            }

            Assert.That(Calculate("exp(-3000)").ContainsKey("exact"), Is.False, "The value is tiny, but not 0.");
            Assert.That(Calculate("(-8)^(1/3) + sin(1/10^20)").ContainsKey("exact"), Is.False, "A real root keeps no rounded value.");
        }
    }

    [Test]
    public void ShowsNoRoundingAsADigit()
    {
        // Both sides are the same angle, which AngouriMath does not see. All that is left of them is rounding:
        var sameAngle = Calculate("arccos(10^12/sqrt(10^24+1)) - arctan(1/10^12)");
        var root = Calculate("sqrt(2)*sqrt(3) - sqrt(6)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sameAngle.ContainsKey("exact"), Is.False);
            Assert.That(Text(sameAngle, "decimal"), Is.EqualTo("0"));
            Assert.That(sameAngle["digits"]!.GetValue<int>(), Is.Zero);
            Assert.That(sameAngle["issues"]!.ToJsonString(), Does.Contain("cannot show that it is exactly 0"));
            Assert.That(Text(root, "exact"), Is.EqualTo("0"));
        }
    }

    [Test]
    public void ShowsNoRoundingAsAPartOfANumber()
    {
        // AngouriMath computes e^(i*pi) with a rounded pi, which leaves a tiny part where the value has none:
        var negativeRoot = Calculate("e^(i*pi)*sqrt(2)");
        var oneDigit = Calculate("e^(i*pi)*sqrt(2)", 1);
        var allDigits = Calculate("e^(i*pi)*sqrt(2)", 100);
        var imaginaryRoot = Calculate("e^(i*pi/2)*sqrt(3)");
        var conjugates = Calculate("e^(i*pi/3) + e^(-i*pi/3)");
        var tiny = Calculate("exp(-2250)*e^(i*pi)*sqrt(2)");
        var integral = Calculate("e^(i*pi)*integral(x^2, x, 0, 1)");
        var equation = Calculate("e^(i*pi)*sqrt(2) = -sqrt(2)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(negativeRoot, "decimal"), Is.EqualTo("-1.4142135623730950488"));
            Assert.That(negativeRoot["digits"]!.GetValue<int>(), Is.EqualTo(20));
            Assert.That(negativeRoot.ContainsKey("issues"), Is.False);
            Assert.That(Text(oneDigit, "decimal"), Is.EqualTo("-1"));
            Assert.That(Text(allDigits, "decimal"), Is.EqualTo("-1.414213562373095048801688724209698078569671875376948073176679737990732478462107038850387534327641573"));
            Assert.That(Text(imaginaryRoot, "decimal"), Is.EqualTo("1.7320508075688772935i"));
            Assert.That(Text(conjugates, "exact"), Is.EqualTo("1"));
            Assert.That(Text(tiny, "decimal"), Is.EqualTo("-9.7259205046212891277e-978"), "The precision has hardly any room left to grow here, and the rounding must not agree with itself.");
            Assert.That(Text(integral, "decimal"), Is.EqualTo("-0.3333333333333"));
            Assert.That(equation["numerically_equal"]!.GetValue<bool>(), Is.True);
            Assert.That(equation["matching_digits"]!.GetValue<int>(), Is.EqualTo(20));
        }
    }

    [Test]
    public void KeepsATinyPartOfANumber()
    {
        // Next to e^(i*pi), rounding covers the tiny part until more digits bring it out.
        // The references are those of Python's decimal module:
        using (Assert.EnterMultipleScope())
        {
            foreach (var (expression, value) in new[]
                     {
                         ("sqrt(2) + i/10^30", "1.4142135623730950488 + 1e-30i"),
                         ("sqrt(2) + i*exp(-3000)", "1.4142135623730950488 + 1.3078390189212504379e-1303i"),
                         ("exp(-70) + i*sqrt(2)", "3.9754497359086468078e-31 + 1.4142135623730950488i"),
                         ("e^(i*pi)*sqrt(2) + i*exp(-70)", "-1.4142135623730950488 + 3.9754497359086468078e-31i"),
                         ("e^(i*pi)*sqrt(2) + i*exp(-200)", "-1.4142135623730950488 + 1.3838965267367375306e-87i"),
                         ("e^(i*pi)*sqrt(2) + i*exp(-890)", "-1.4142135623730950488 + 3.0054610645965931474e-387i"),
                         ("e^(i*pi/2)*sqrt(2) - exp(-70)", "-3.9754497359086468078e-31 + 1.4142135623730950488i"),
                         ("e^(i*pi)*10^60*sqrt(2) + i", "-1.4142135623730950488e+60 + 1i"),
                     })
            {
                var result = Calculate(expression);
                Assert.That(Text(result, "decimal"), Is.EqualTo(value), expression);
                Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(20), expression);
            }
        }
    }

    [Test]
    public void SaysWhenRoundingDecidesBetweenTwoValues()
    {
        // The logarithm jumps from i*pi to -i*pi at a negative number. The rounding of e^(i*pi) is recognized, but next to it, the tiny part
        // of the other number looks like rounding as well with one of the two precisions:
        var logarithm = Calculate("ln(e^(i*pi)*sqrt(2)) + ln(-sqrt(2) - e^(-196)*i)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(logarithm["digits"]!.GetValue<int>(), Is.Zero);
            Assert.That(logarithm["issues"]!.ToJsonString(), Does.Contain("No digit of the value is certain"));
        }
    }

    [TestCase("ln(e^(i*pi)*sqrt(2))", "0.34657359027997265471 + 3.1415926535897932385i")]
    [TestCase("ln(-sqrt(2) - 10^(-40)*i)", "0.34657359027997265471 - 3.1415926535897932385i")]
    [TestCase("ln(-sqrt(2) - 10^(-85)*i)", "0.34657359027997265471 - 3.1415926535897932385i")]
    [TestCase("ln(-sqrt(2) - 10^(-200)*i)", "0.34657359027997265471 - 3.1415926535897932385i")]
    [TestCase("ln(-sqrt(2) - e^(-90)*i)", "0.34657359027997265471 - 3.1415926535897932385i")]
    [TestCase("ln(-sqrt(2) - e^(-196)*i)", "0.34657359027997265471 - 3.1415926535897932385i")]
    [TestCase("sqrt(-sqrt(4 + sqrt(2)) - 10^(-30)*i)", "3.2778279846750194111e-31 - 1.5254003637093621032i")]
    public void TellsRoundingFromATinyPartAtAJump(string expression, string value)
    {
        var result = Calculate(expression);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "decimal"), Is.EqualTo(value));
            Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(20));
        }
    }

    [Test]
    public void KeepsATinyValueWithinAFunction()
    {
        var angle = Calculate("arctan(1/10^600)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(angle.ContainsKey("exact"), Is.False, "The value is tiny, but not 0.");
            Assert.That(Text(angle, "decimal"), Is.EqualTo("1e-600"));
            Assert.That(Calculate("2 + sin(1/10^600)").ContainsKey("exact"), Is.False);
        }
    }

    [Test]
    public void TakesTheRootOfANegativeNumberWithALongExponent()
    {
        // Reducing the fraction in the exponent would take minutes:
        var result = Calculate("(-8)^(1/3 + 1/10^600)", 5);
        Assert.That(result.ContainsKey("exact"), Is.False);
    }

    [Test]
    public void IntegratesADefiniteIntegralNumerically()
    {
        var result = Calculate("integral(x^3/(e^x-1), x, 0, +oo)");
        var digits = result["digits"]!.GetValue<int>();
        var exact = Math.Pow(Math.PI, 4) / 15;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(digits, Is.InRange(12, 15), "A double carries no more, and the estimated error of the quadrature is conservative.");
            Assert.That(double.Parse(result["decimal"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(exact).Within(Math.Pow(10, 1 - digits) * exact), "Every digit reported is right.");
            Assert.That(result["approximate"]!.GetValue<bool>(), Is.True);
            Assert.That(result.ContainsKey("estimated_error"), Is.True);
            Assert.That(result.ContainsKey("exact"), Is.False);
            Assert.That(result["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Has.Some.Contains("was integrated numerically"));
            Assert.That(result["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Has.Some.StartsWith("Only "), "Fewer digits than asked for are certain.");
        }
    }

    [Test]
    public void TakesABoundWhoseImaginaryPartIsOnlyRounding()
    {
        // Both bounds are sqrt(2), and the integral of x from 0 to there is 1:
        var rounded = Calculate("integral(x, x, 0, -e^(i*pi)*sqrt(2))");
        var exact = Calculate("integral(x, x, 0, sqrt(2))");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(rounded, "decimal"), Is.EqualTo("1"));
            Assert.That(rounded["digits"]!.GetValue<int>(), Is.EqualTo(exact["digits"]!.GetValue<int>()));
            Assert.That(Refusal("integral(x, x, 0, sqrt(2) + i/10^30)"), Does.EndWith("is not a real number."), "This imaginary part is there.");
            Assert.That(Refusal("integral(x, x, 0, -e^(i*pi)*sqrt(2) + i*exp(-70))"), Does.EndWith("is not a real number."), "Rounding covers this one until more digits bring it out.");
        }
    }

    [Test]
    public void ComputesAroundAnIntegral()
    {
        var result = Calculate("1 + integral(e^(-x^2), x, -oo, +oo)");
        Assert.That(double.Parse(result["decimal"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(1 + Math.Sqrt(Math.PI)).Within(1e-13));
    }

    [Test]
    public void ChecksTheExampleEquation()
    {
        var result = Calculate("integral(x^3/(e^x-1), x, 0, +oo) = pi^4/15");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["numerically_equal"]!.GetValue<bool>(), Is.True);
            Assert.That(result["matching_digits"]!.GetValue<int>(), Is.InRange(12, 15));
            Assert.That(result["left"]!["approximate"]!.GetValue<bool>(), Is.True);
            Assert.That(result["right"]!["expression"]!.GetValue<string>(), Is.EqualTo("pi ^ 4 / 15"));
            Assert.That(result.ContainsKey("exactly_equal"), Is.False, "Only two exact sides settle an equation.");
        }
    }

    [Test]
    public void SettlesAnEquationOfExactValues()
    {
        var equal = Calculate("2 + 2 = 4");
        var close = Calculate("1/3 = 0.333");
        var beyondTheDigits = Calculate("1/3 = 333333333333333333333333333333/1000000000000000000000000000000");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(equal["exactly_equal"]!.GetValue<bool>(), Is.True);
            Assert.That(equal["numerically_equal"]!.GetValue<bool>(), Is.True);
            Assert.That(close["exactly_equal"]!.GetValue<bool>(), Is.False);
            Assert.That(close["numerically_equal"]!.GetValue<bool>(), Is.False);
            Assert.That(close["matching_digits"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(beyondTheDigits["numerically_equal"]!.GetValue<bool>(), Is.True, "Twenty digits agree.");
            Assert.That(beyondTheDigits["exactly_equal"]!.GetValue<bool>(), Is.False, "The exact values differ all the same.");
        }
    }

    [Test]
    public void RefusesWhatHasNoNumericValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refusal("1/0"), Does.Contain("has no value: it evaluates to NaN"));
            Assert.That(Refusal("x + 1"), Does.Contain("contains the variable x, so it has no numeric value. compute_symbolically works with variables."));
            Assert.That(Refusal("a*b"), Does.Contain("contains the variables a, b,"));
            Assert.That(Refusal("1 < 2"), Does.Contain("is a statement, such as a comparison"));
            Assert.That(Refusal("(10^9)!"), Does.Contain("digits as an exact number"));
            Assert.That(() => Calculate("integral(x^2, x)"), Throws.InstanceOf<MathComputationException>());
            Assert.That(Refusal("sum(1/k, k, 1, 1000)"), Is.EqualTo("'sum(1 / k, k, 1, 1000)' has no value the tool can compute as a single number, as for a sum without a closed form, an infinite sum, or a matrix."), "AngouriMath sums only in closed form; its own message tells a developer to call EvaluableNumerical.");
            Assert.That(Refusal("sum(1/k^2, k, 1, +oo)"), Does.Contain("has no value the tool can compute as a single number"));
            Assert.That(Refusal("[1, 2] + [3, 4]"), Does.Contain("has no value the tool can compute as a single number"));
        }
    }

    [Test]
    public void ComputesDivisorsMultiplesAndSumsInClosedForm()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(Calculate("gcd(12, 18)"), "exact"), Is.EqualTo("6"));
            Assert.That(Text(Calculate("lcm(4, 6, 10)"), "exact"), Is.EqualTo("60"), "Three arguments nest into two calls.");
            Assert.That(Text(Calculate("gcd(2^100, 6^50)"), "exact"), Is.EqualTo("1125899906842624"));
            Assert.That(Text(Calculate("sum(k^2, k, 1, 100)"), "exact"), Is.EqualTo("338350"));
            Assert.That(Text(Calculate("sum(k, k, 1, 10^7)"), "exact"), Is.EqualTo("50000005000000"), "AngouriMath sums in closed form, never term by term.");
            Assert.That(Text(Calculate("sum(k, k, 10, 1)"), "exact"), Is.EqualTo("0"), "An empty sum is 0.");
        }
    }

    [Test]
    public void ComputesTheSpecialFunctionsWhichSolvingAndIntegratingReturn()
    {
        // The references are those of Python's decimal module:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RelativeError(Calculate("lambertw(0, 2)"), "0.85260550201372549134647241469531746689845330015140"), Is.LessThan(1e-19), "W(2) solves w * e^w = 2.");
            Assert.That(RelativeError(Calculate("productlog(2)"), "0.85260550201372549134647241469531746689845330015140"), Is.LessThan(1e-19));
            Assert.That(RelativeError(Calculate("gamma(2, 1)"), "0.73575888234288464319104754032292173489162226206354"), Is.LessThan(1e-19), "gamma(2, 1) is 2/e.");
            Assert.That(RelativeError(Calculate("polygamma(1, 1)"), "1.64493406684822643647241516664602518921894990120680"), Is.LessThan(1e-19), "polygamma(1, 1) is pi^2/6.");
            Assert.That(RelativeError(Calculate("integral(lambertw(0, x), x, 0, 1)"), "0.33036612476168058323"), Is.LessThan(1e-12), "The integrand compiles; the integral is W(1) - 2 + 1/W(1).");
            Assert.That(Refusal("polygamma(101, 2)"), Does.EndWith("so the order is limited to 100."));
            Assert.That(Refusal("gamma(1/2, 10^4)"), Does.EndWith("so the absolute value of z is limited to 1,000."));
        }
    }

    [Test]
    public void RefusesAnIntegrandWithoutValuesPointByPointInItsOwnWords()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var integral in new[] { "integral(gamma(2, x), x, 0, 1)", "integral(derivative(sin(x)*x, x), x, 0, 1)", "integral(limit(sin(x*t)/t, t, 0), x, 0, 1)" })
                Assert.That(Refusal(integral), Does.EndWith("cannot be evaluated point by point, which a numerical integration needs, e.g., since it holds gamma(a, z), a derivative, or a limit."), integral);
        }
    }

    [Test]
    public void RefusesAnIntegralItCannotIntegrate()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refusal("integral(1/x, x, -1, 1)"), Does.StartWith("The integrand of 'integral(1 / x, x, -1, 1)' has no finite value at x = 0, inside the interval of integration."));
            Assert.That(Refusal("integral(sin(x)/x, x, 0, +oo)"), Does.StartWith("The numerical integration of 'integral(sin(x) / x, x, 0, +oo)' did not settle."));
            Assert.That(Refusal("integral(integral(x*y, y, 0, 1), x, 0, 1)"), Does.Contain("depends on the variable of an outer integral"));
        }
    }

    [Test]
    public async Task ExecutesThroughTheComputationService()
    {
        var tool = new CalculateTool(new MathComputationService(NullLogger<MathComputationService>.Instance));
        var result = await tool.ExecuteAsync(Arguments("""{"expression": "547 / 57576", "digits": 5}"""), null!);

        Assert.That(result.JsonContent!["decimal"]!.GetValue<string>(), Is.EqualTo("0.0095005"));
    }

    [Test]
    public void RefusesDigitsOutsideTheRange()
    {
        var tool = new CalculateTool(new MathComputationService(NullLogger<MathComputationService>.Instance));
        var tooMany = Arguments("""{"expression": "1/3", "digits": 101}""");
        var none = Arguments("""{"expression": "1/3", "digits": 0}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => tool.ExecuteAsync(tooMany, null!), Throws.ArgumentException.With.Message.EqualTo("Argument 'digits' must be at most 100, but was 101. Leave it out to get 20 significant digits."));
            Assert.That(() => tool.ExecuteAsync(none, null!), Throws.ArgumentException);
        }
    }
}