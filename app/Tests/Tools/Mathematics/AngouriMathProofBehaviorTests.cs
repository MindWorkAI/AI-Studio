using AngouriMath;
using AngouriMath.Core;
using AngouriMath.Core.Budgets;
using AngouriMath.Core.Transformations;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Pins how AngouriMath proves and refutes that two expressions are equal.
/// </summary>
/// <remarks>
/// MathS.AreEqual first looks for a counterexample at twelve fixed points, then rewrites both sides by
/// its rules until they meet, the rules run out, or the budget is spent. Its answer alone is not enough
/// for the tools: the rules prove no polynomial identity, a refutation can be wrong, and an equality can be
/// proved between two expressions without any value. Each test names what the tools have to make up for.
/// An update of AngouriMath which changes any of it fails here first, see AngouriMathBehaviorTests.
/// </remarks>
[TestFixture]
public sealed class AngouriMathProofBehaviorTests
{
    private const long STEPS = 5_000;

    /// <summary>
    /// The points at which AngouriMath looks for a counterexample over the real numbers, in their order.
    /// </summary>
    private static readonly string[] REAL_POINTS = ["7/5", "-3/7", "13/4", "-11/5", "2/9", "-5/3"];

    /// <summary>
    /// The further points over the complex numbers, which follow those over the real numbers.
    /// </summary>
    private static readonly string[] FURTHER_COMPLEX_POINTS = ["2/3 + 5/4 * i", "-7/6 + 1/3 * i", "1/5 - 9/7 * i", "-2/7 + 19/5 * i"];

    private static Entity Parse(string text)
    {
        using var _ = MathS.Settings.ExplicitParsingOnly.Set(true);
        return MathS.FromString(text);
    }

    private static EqualityAnswer Ask(string left, string right, Soundness soundness = Soundness.Sound, Domain domain = Domain.Real, long steps = STEPS)
        => MathS.AreEqual(Parse(left), Parse(right), new WorkBudget { Steps = steps }, soundness, domain);

    [TestCase("(x+1)^2", "x^2 + 2*x + 1")]
    [TestCase("x/x", "1")]
    [TestCase("(x^2-1)/(x-1)", "x + 1")]
    [TestCase("1/x + 1/y", "(x+y)/(x*y)")]
    [TestCase("sin(2*x)", "2*sin(x)*cos(x)")]
    public void TheRulesRunOutBeforeTheyProveACommonIdentity(string left, string right)
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var soundness in new[] { Soundness.Sound, Soundness.SoundUnderAssumptions })
            {
                var answer = Ask(left, right, soundness);
                Assert.That(answer.Verdict, Is.EqualTo(EqualityVerdict.Unknown), $"{soundness}: the tools need a proof of their own for polynomials and fractions.");
                Assert.That(answer.Budget.Completed, Is.True, $"{soundness}: no rule applies anymore, so a larger budget changes nothing.");
            }
        }
    }

    [TestCase("sin(x)^2 + cos(x)^2", "1")]
    [TestCase("abs(-x)", "abs(x)")]
    [TestCase("arcsin(x) + arccos(x)", "pi/2")]
    public void SomeIdentitiesAreProvedWithoutConditions(string left, string right)
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var soundness in new[] { Soundness.Sound, Soundness.SoundUnderAssumptions })
            {
                var answer = Ask(left, right, soundness);
                Assert.That(answer.Verdict, Is.EqualTo(EqualityVerdict.Equal), soundness.ToString());
                Assert.That(answer.Justification, Is.EqualTo(Soundness.Sound), $"{soundness}: the proof names the weakest rule it used, not the weakest it was allowed.");
                Assert.That(answer.Assumptions, Is.Empty, soundness.ToString());
            }
        }
    }

    [TestCase("e^(x+y)", "e^x * e^y")]
    [TestCase("x^2 * x^3", "x^5")]
    [TestCase("tan(x)", "sin(x)/cos(x)")]
    [TestCase("sqrt(2)*sqrt(3)", "sqrt(6)")]
    [TestCase("log(2, 8)", "3")]
    public void OtherIdentitiesNeedRulesWithConditions(string left, string right)
    {
        var sound = Ask(left, right);
        var conditional = Ask(left, right, Soundness.SoundUnderAssumptions);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sound.Verdict, Is.EqualTo(EqualityVerdict.Unknown));
            Assert.That(conditional.Verdict, Is.EqualTo(EqualityVerdict.Equal));
            Assert.That(conditional.Justification, Is.EqualTo(Soundness.SoundUnderAssumptions));
            Assert.That(conditional.Assumptions, Is.Not.Empty, "They name the rules, not the values for which the identity holds, so the tools ask DomainConditionIn instead.");
        }
    }

    [Test]
    public void ARefutationComesWithItsPoint()
    {
        var answer = Ask("sqrt(x^2)", "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Verdict, Is.EqualTo(EqualityVerdict.NotEqual));
            Assert.That(answer.Witness![MathS.Var("x")], Is.EqualTo(Entity.Number.Rational.Create(-3, 7)), "The points of NumericCheck are all positive, so it does not find this one.");
            Assert.That(Ask("2", "3").Witness, Is.Empty, "Without variables, there is nothing to name.");
        }
    }

    [Test]
    public void ARefutationOverTheComplexNumbersCanBeWrong()
    {
        // Evaluating takes the real root of a negative number, while the bounds of the refutation take the principal one:
        var x = MathS.Var("x");
        var point = Entity.Number.Rational.Create(-3, 7);
        var answer = Ask("x^x * x^x", "x^(2*x)", domain: Domain.Complex);
        var difference = (Parse("x^x * x^x") - Parse("x^(2*x)")).Substitute(x, point).EvalNumerical();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Verdict, Is.EqualTo(EqualityVerdict.NotEqual));
            Assert.That(answer.Witness![x], Is.EqualTo(point));
            Assert.That(difference.Abs().EDecimal.ToDouble(), Is.LessThan(1e-50), "Both sides are 2.067... there, so the tools evaluate every counterexample themselves.");
            Assert.That(Ask("x^x * x^x", "x^(2*x)").Verdict, Is.EqualTo(EqualityVerdict.Unknown), "Over the real numbers, the point does not count.");
        }
    }

    [Test]
    public void TwoExpressionsWithoutAValueAreEqual()
    {
        var answer = Ask("1/0", "1/0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Verdict, Is.EqualTo(EqualityVerdict.Equal));
            Assert.That(answer.Justification, Is.EqualTo(Soundness.Sound), "So the tools count a proof only when both sides have a value somewhere.");
        }
    }

    [Test]
    public void TheSameQuestionTakesTheSameSteps()
    {
        var first = Ask("(x+1)^2", "x^2 + 2*x + 1", Soundness.SoundUnderAssumptions);
        var second = Ask("(x+1)^2", "x^2 + 2*x + 1", Soundness.SoundUnderAssumptions);
        var tooFew = Ask("sin(x)^2 + cos(x)^2", "1", steps: 20);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Budget.IsDeterministic, Is.True, "A budget of steps gives the same answer on every device; one of time would not.");
            Assert.That(second.Budget.Steps, Is.EqualTo(first.Budget.Steps));
            Assert.That(tooFew.Verdict, Is.EqualTo(EqualityVerdict.Unknown), "Out of steps, the answer is open, not wrong.");
            Assert.That(tooFew.Budget.Completed, Is.False);
        }
    }

    [Test]
    public void AProofIgnoresTheCancellationToken()
    {
        var verdict = Task.Run(() =>
        {
            using var source = new CancellationTokenSource();
            source.Cancel();
            MathS.Multithreading.SetLocalCancellationToken(source.Token);
            return Ask("sin(x)^2 + cos(x)^2", "1").Verdict;
        }).Result;

        Assert.That(verdict, Is.EqualTo(EqualityVerdict.Equal), "Only the size of the expressions and the steps bound a proof, not the time budget of MathComputationService.");
    }

    [Test]
    public void ACounterexampleIsLookedForAtFixedPoints()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PointsOf(Domain.Real), Is.EqualTo(REAL_POINTS), "The tools check beforehand whether the expressions can be evaluated at these points, since AngouriMath does so without a limit.");
            Assert.That(PointsOf(Domain.Complex), Is.EqualTo(REAL_POINTS.Concat(FURTHER_COMPLEX_POINTS)));
        }
    }

    [Test]
    public void EachVariableStartsFivePointsFurther()
    {
        var x = MathS.Var("x");
        var y = MathS.Var("y");
        var z = MathS.Var("z");
        var real = Ask("z + 1000*y + 10^6*x", "0").Witness!;
        var complex = Ask("z + 1000*y + 10^6*x", "0", domain: Domain.Complex).Witness!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { real[x], real[y], real[z] }.Select(value => value.ToString()), Is.EqualTo(new[] { "7/5", "-5/3", "2/9" }), "The variables count in the order of their names, not of their occurrence.");
            Assert.That(new[] { complex[x], complex[y], complex[z] }.Select(value => value.ToString()), Is.EqualTo(new[] { "7/5", "-5/3", "7/5" }));
        }
    }

    [Test]
    public void TheDomainConditionSaysWhereAnExpressionHasAValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ConditionOf("x/x", Domain.Real), Is.EqualTo("not x = 0"));
            Assert.That(ConditionOf("1/(x-1)", Domain.Real), Is.EqualTo("not x - 1 = 0"));
            Assert.That(ConditionOf("tan(x)", Domain.Real), Is.EqualTo("not cos(x) = 0"));
            Assert.That(ConditionOf("x^2 + sin(x)", Domain.Real), Is.EqualTo("True"));
            Assert.That(ConditionOf("sqrt(x)", Domain.Real), Is.EqualTo("x >= 0"));
            Assert.That(ConditionOf("sqrt(x)", Domain.Complex), Is.EqualTo("True"));
            Assert.That(ConditionOf("ln(x)", Domain.Real), Is.EqualTo("x > 0"));
            Assert.That(ConditionOf("ln(x)", Domain.Complex), Is.EqualTo("not x = 0"));
            Assert.That(ConditionOf("x^(1/3)", Domain.Real), Is.EqualTo("True"), "The cube root of a negative number is the real one.");
        }
    }

    [TestCase("sin(2*x) - 2*sin(x)*cos(x)", "0")]
    [TestCase("sin(3*x) - (3*sin(x) - 4*sin(x)^3)", "0")]
    [TestCase("cosh(x)^2 - sinh(x)^2 - 1", "0")]
    [TestCase("1 + tan(x)^2 - 1/cos(x)^2", "0 provided not cos(x) = 0")]
    [TestCase("a*((-b+sqrt(b^2-4*a*c))/(2*a))^2 + b*(-b+sqrt(b^2-4*a*c))/(2*a) + c", "0 provided not a = 0")]
    [TestCase("sqrt(x)*sqrt(y) - sqrt(x*y)", "sqrt(x) * sqrt(y) - sqrt(x * y)")]
    [TestCase("ln(x^2) - 2*ln(x)", "ln(x ^ 2) - 2 * ln(x)")]
    public void SimplifyingADifferenceFindsWhatTheRulesDoNot(string difference, string expected)
    {
        // It stays open where the identity holds for some values only, such as sqrt(x)*sqrt(y) = sqrt(x*y):
        Assert.That(Parse(difference).Simplify().ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// The points at which AngouriMath looks for a counterexample, read off its answers: a polynomial which is
    /// zero at every point found so far is refuted at the next one.
    /// </summary>
    private static List<string> PointsOf(Domain domain)
    {
        const int MORE_THAN_THERE_ARE = 20;

        var points = new List<string>();
        while (points.Count < MORE_THAN_THERE_ARE)
        {
            var polynomial = string.Concat(points.Select(point => $"(x - ({point}))*")) + "(x + 1000)";
            var answer = Ask(polynomial, "0", domain: domain, steps: 100);
            if (answer.Verdict is not EqualityVerdict.NotEqual)
                break;

            points.Add(answer.Witness!.Single().Value.ToString());
        }

        return points;
    }

    private static string ConditionOf(string text, Domain domain) => Parse(text).DomainConditionIn(domain).ToString();
}