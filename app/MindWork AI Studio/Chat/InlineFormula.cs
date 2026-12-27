using System.Collections.Frozen;

namespace AIStudio.Chat;

/// <summary>
/// Tells which formulas within the text of a chat need MathJax.
/// </summary>
/// <remarks>
/// MudMarkdown sets a formula between $ itself, without any script, but knows only a fixed list of commands and shows
/// every other one in red. So a formula goes to MathJax when it has a command which is not on that list, such as \ce or
/// \begin. It also goes there when it has TeX inside a group which MudMarkdown shows letter by letter, such as the
/// exponent in \mathrm{m^2}. All other formulas stay with MudMarkdown, since a text may hold hundreds of them.<br/>
/// <br/>
/// A command joins the list once MudMarkdown shows it the way TeX means it. Knowing it is not enough: MudMarkdown also
/// takes \bigl, but ignores the size, takes \color, but drops the color, and sets \bmod right behind the letter before it.
/// Such a command stays off the list, and MathJax typesets its formula. MarkdownRenderingTests check that MudMarkdown
/// still knows every command on the list, but not how it looks.
/// </remarks>
internal static class InlineFormula
{
    /// <summary>
    /// What stands for TeX inside a group of text: a command, a script, another group, a space, or a formula.
    /// </summary>
    private const string TEX_CHARACTERS = @"\^_{~$";

    /// <summary>
    /// The commands whose group MudMarkdown shows letter by letter. The commands \rm and \bf are left out on purpose:
    /// they take no group, but change everything behind them, and MudMarkdown would apply them to one letter.
    /// </summary>
    internal static readonly FrozenSet<string> TEXT_COMMANDS = FrozenSet.Create(StringComparer.Ordinal,
        "boldsymbol", "mathbb", "mathbf", "mathcal", "mathfrak", "mathit", "mathrm", "mathscr", "mathsf", "mathtt", "mbox",
        "operatorname", "text", "textbf", "textit", "textrm");

    /// <summary>
    /// The other commands which MudMarkdown knows.
    /// </summary>
    internal static readonly FrozenSet<string> COMMANDS = FrozenSet.Create(StringComparer.Ordinal,

        // Greek letters:
        "alpha", "beta", "chi", "delta", "Delta", "epsilon", "eta", "gamma", "Gamma", "iota", "kappa", "lambda", "Lambda",
        "mu", "nu", "omega", "Omega", "phi", "Phi", "pi", "Pi", "psi", "Psi", "rho", "sigma", "Sigma", "tau", "theta",
        "Theta", "upsilon", "Upsilon", "varepsilon", "varphi", "varpi", "varrho", "varsigma", "vartheta", "xi", "Xi", "zeta",

        // Other letters and symbols:
        "aleph", "angle", "complement", "ell", "emptyset", "exists", "forall", "hbar", "Im", "imath", "infty", "jmath",
        "nabla", "neg", "nexists", "partial", "Re", "triangle", "varnothing",

        // Operators and relations:
        "approx", "ast", "because", "bullet", "cap", "cdot", "circ", "colon", "cong", "cup", "dagger", "ddagger", "div",
        "equiv", "ge", "geq", "geqslant", "gg", "gt", "in", "land", "le", "leq", "leqslant", "ll", "lor", "lt", "mid", "mp",
        "ne", "neq", "ngeq", "ni", "nleq", "notin", "odot", "ominus", "oplus", "oslash", "otimes", "parallel", "perp", "pm",
        "propto", "setminus", "sim", "simeq", "star", "subset", "subseteq", "subsetneq", "supset", "supseteq", "supsetneq",
        "therefore", "times", "vee", "wedge",

        // Arrows and dots:
        "cdotp", "cdots", "ddots", "dots", "dotsb", "dotsc", "downarrow", "gets", "hookrightarrow", "iff", "implies",
        "ldots", "leftarrow", "Leftarrow", "leftrightarrow", "Leftrightarrow", "longleftarrow", "Longleftarrow",
        "longleftrightarrow", "Longleftrightarrow", "longrightarrow", "Longrightarrow", "mapsto", "nearrow", "prime",
        "rightarrow", "Rightarrow", "searrow", "to", "uparrow", "updownarrow", "vdots",

        // Delimiters and characters with a meaning in TeX:
        "backslash", "langle", "lbrace", "lceil", "left", "lfloor", "lvert", "lVert", "rangle", "rbrace", "rceil", "rfloor",
        "right", "rvert", "rVert", "vert", "Vert", "|", "{", "}", "%", "$", "&", "#", "_",

        // Large operators and integrals:
        "bigcap", "bigcup", "bigoplus", "bigotimes", "coprod", "iiint", "iint", "int", "oint", "prod", "sum",

        // Functions:
        "arccos", "arcsin", "arctan", "arg", "cos", "cosh", "cot", "coth", "csc", "deg", "det", "dim", "exp", "gcd", "hom",
        "inf", "ker", "lg", "lim", "liminf", "limsup", "ln", "log", "max", "min", "Pr", "sec", "sin", "sinh", "sup", "tan",
        "tanh",

        // Spaces:
        ",", ":", ">", ";", "!", " ", "quad", "qquad",

        // Accents and lines:
        "acute", "bar", "breve", "check", "ddot", "dot", "grave", "hat", "overbrace", "overline", "overrightarrow", "tilde",
        "underbrace", "underline", "vec", "widehat", "widetilde",

        // Fractions and roots:
        "binom", "cfrac", "dbinom", "dfrac", "frac", "sqrt", "tbinom", "tfrac");

    /// <summary>
    /// Checks whether MudMarkdown cannot show a formula as a whole.
    /// </summary>
    /// <param name="formula">The formula, without the markers around it.</param>
    /// <returns>True when MathJax has to typeset the formula.</returns>
    public static bool NeedsMathJax(ReadOnlySpan<char> formula)
    {
        var commands = COMMANDS.GetAlternateLookup<ReadOnlySpan<char>>();
        var textCommands = TEXT_COMMANDS.GetAlternateLookup<ReadOnlySpan<char>>();
        while (true)
        {
            var start = formula.IndexOf('\\');
            if (start < 0)
                return false;

            formula = formula[(start + 1)..];
            var name = formula[..CountNameCharacters(formula)];
            formula = formula[name.Length..];
            if (textCommands.Contains(name))
            {
                if (HasTeXInText(formula))
                    return true;
            }
            else if (!commands.Contains(name))
                return true;
        }
    }

    /// <summary>
    /// Counts the characters of the command name at the start of a text: all letters, or else a single character.
    /// </summary>
    private static int CountNameCharacters(ReadOnlySpan<char> text)
    {
        var count = 0;
        while (count < text.Length && char.IsAsciiLetter(text[count]))
            count++;

        return count == 0 ? Math.Min(1, text.Length) : count;
    }

    /// <summary>
    /// Checks whether the text of a command holds more than text.
    /// </summary>
    /// <param name="formula">The formula behind the name of the command.</param>
    private static bool HasTeXInText(ReadOnlySpan<char> formula)
    {
        formula = formula.TrimStart();
        if (formula.IsEmpty)
            return false;

        // Without a group, a single character is the text, such as in \mathbb R. A star belongs to the command:
        if (formula[0] is not '{')
            return formula[0] is '\\' or '*';

        // The first closing brace ends the group, since any brace which opens before it is TeX:
        formula = formula[1..];
        var end = formula.IndexOf('}');
        return formula[..(end < 0 ? formula.Length : end)].ContainsAny(TEX_CHARACTERS);
    }
}