using System.Drawing;

using WebColor = System.Drawing.Color;

namespace AIStudio.Tools;

/// <summary>
/// The rules of the Lua filter for Pandoc which prepare the formulas of an answer for the format of the document.
/// </summary>
/// <remarks>
/// The chat shows formulas with MathJax, whose extensions know commands which neither Pandoc nor plain LaTeX knows, such as
/// \ce for chemistry. Pandoc copies a formula into a LaTeX document as it is, so the document has to load the packages with
/// these commands; without them, LaTeX stops at the first one. For every other format, Pandoc reads the formula and leaves
/// one it does not understand as LaTeX in the text. So the rules rewrite such a formula with commands which Pandoc knows,
/// and keep the result only when Pandoc understands it: otherwise, the reader gets what the model wrote.
///
/// PandocExportFilter runs these rules after its own. So they see only formulas which reach nothing beyond the document, and
/// whatever they write into the preamble comes from here, never from an answer. A rule must not turn text of a formula into
/// a command, since nobody checks the formula again.
/// </remarks>
internal static class PandocFormulaRules
{
    /// <summary>
    /// What a LaTeX document needs for the formulas which the chat shows, in the order of the preamble.
    /// </summary>
    /// <remarks>
    /// The document gets only what its formulas use. Every entry was typeset with pdfLaTeX and LuaLaTeX, alone and together
    /// with all others. An extension without names needs nothing: amsmath, which Pandoc loads, knows \boldsymbol.
    /// </remarks>
    internal static readonly IReadOnlyList<LatexFormulaSupport> LATEX_SUPPORT =
    [
        new("amscd", "CD minCDarrowwidth", @"\usepackage{amscd}"),
        new("boldsymbol", string.Empty, string.Empty),

        // The rules write the character itself, except for one which TeX could take for something else:
        new("unicode", "unicode", @"\providecommand{\unicode}[1]{\text{U+#1}}"),

        // xcolor, which Pandoc loads, knows names such as ForestGreen only with this option:
        new("color", "color textcolor colorbox fcolorbox definecolor", string.Empty, "dvipsnames"),

        // Pandoc loads the package itself since version 3.8, but not for \cancelto. Loading it twice does no harm:
        new("cancel", "cancel bcancel xcancel cancelto", @"\usepackage{cancel}"),

        new("mathtools",
            """
            Aboxed adjustlimits ArrowBetweenLines bigtimes Colonapprox colonapprox Coloneq coloneq Coloneqq coloneqq
            colonsim Colonsim cramped crampedclap crampedllap crampedrlap crampedsubstack dblcolon
            DeclarePairedDelimiter DeclarePairedDelimiterX DeclarePairedDelimiterXPP bmatrix* Bmatrix* Bsmallmatrix
            bsmallmatrix Bsmallmatrix* bsmallmatrix* cases* crampedsubarray dcases dcases* drcases drcases* lgathered
            matrix* multlined pmatrix* psmallmatrix psmallmatrix* rcases rcases* rgathered smallmatrix* spreadlines
            vmatrix* Vmatrix* Vsmallmatrix vsmallmatrix vsmallmatrix* Vsmallmatrix* eqcolon Eqcolon Eqqcolon eqqcolon
            lparen mathclap mathllap mathmakebox mathmbox mathrlap mathtoolsset MoveEqLeft MTFlushSpaceAbove
            MTFlushSpaceBelow ndownarrow newtagform nuparrow ordinarycolon overbracket prescript refeq renewtagform
            rparen shortvdotswithin splitdfrac splitfrac underbracket usetagform vdotswithin xhookleftarrow
            xhookrightarrow xLeftarrow xleftharpoondown xleftharpoonup xleftrightarrow xLeftrightarrow
            xleftrightharpoons xmapsto xmathstrut xRightarrow xrightharpoondown xrightharpoonup xrightleftharpoons
            """,
            @"\usepackage{mathtools}"),

        new("extpfeil", "xtwoheadrightarrow xtwoheadleftarrow xlongequal xtofrom", @"\usepackage{extpfeil}"),

        new("braket", "bra ket braket set Bra Ket Braket Set ketbra Ketbra",
            """
            \usepackage{braket}
            \providecommand{\ketbra}[2]{\ket{#1}\bra{#2}}
            \providecommand{\Ketbra}[2]{\Ket{#1}\Bra{#2}}
            """),

        new("mhchem", "ce", @"\usepackage[version=4]{mhchem}"),

        // The package of the same name stops LuaLaTeX with the fonts of Pandoc:
        new("gensymb", "degree celsius ohm micro perthousand",
            """
            \providecommand{\degree}{\ensuremath{{}^{\circ}}}
            \providecommand{\celsius}{\ensuremath{{}^{\circ}\mathrm{C}}}
            \providecommand{\ohm}{\ensuremath{\Omega}}
            \providecommand{\micro}{\ensuremath{\mu}}
            \providecommand{\perthousand}{\text{\textperthousand}}
            """),

        // LaTeX has no counterpart, so the document shows what is enclosed. The command takes a notation, maybe attributes, and the formula:
        new("enclose", "enclose",
            """
            \providecommand{\enclose}[1]{\enclosedformula}
            \providecommand{\enclosedformula}[2][]{#2}
            """),

        new(string.Empty, "lt gt omicron",
            """
            \providecommand{\lt}{<}
            \providecommand{\gt}{>}
            \providecommand{\omicron}{o}
            """),

        // LuaLaTeX and XeLaTeX know the command already:
        new(string.Empty, "mathscr", @"\ifdefined\mathscr\else\usepackage{mathrsfs}\fi"),
    ];

    /// <summary>
    /// The commands which scientific papers and Wikipedia use although neither MathJax nor Pandoc knows most of them, each with
    /// what it stands for in every format.
    /// </summary>
    /// <remarks>
    /// They reach an answer when a model quotes a formula of a web page, see WebPageFormulas. The chat has the same list in
    /// chat-math.js. A substitute holds only commands which Pandoc and the packages it loads know, so no document needs a
    /// package for it. LaTeX itself would stop at most of these commands, and it takes \and for the next author of a document.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, string> SUBSTITUTES = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["and"] = @"\land",
        ["bm"] = @"\boldsymbol",
        ["C"] = @"\mathbb{C}",
        ["Complex"] = @"\mathbb{C}",
        ["footnotesize"] = string.Empty,
        ["mathbbm"] = @"\mathbb",
        ["mathds"] = @"\mathbb",
        ["N"] = @"\mathbb{N}",
        ["NVar"] = string.Empty,
        ["Q"] = @"\mathbb{Q}",
        ["R"] = @"\mathbb{R}",
        ["sgn"] = @"\operatorname{sgn}",
        ["Z"] = @"\mathbb{Z}",
    };

    /// <summary>
    /// The rules, which add themselves to the list "rules" of PandocExportFilter.
    /// </summary>
    public static readonly string LUA =
        $$$"""
        do
          local LATEX_SUPPORT = {
        {{{string.Join('\n', LATEX_SUPPORT.Select(ToLua))}}}
          }

          -- The names which a browser knows, and so the chat. LaTeX knows but a few of them.
          local WEB_COLORS = {
            {{{string.Join(", ", Enum.GetValues<KnownColor>().Select(WebColor.FromKnownColor).Where(color => !color.IsSystemColor).Select(ToLua))}}}
          }

        {{{PandocChemistryRules.LUA}}}

          local SUBSTITUTES = {
        {{{string.Join('\n', SUBSTITUTES.Select(ToLua))}}}
          }

          -- A formula which defines commands itself may mean something else by the same name, so it stays:
          local function with_substitutes(formula)
            for _, definition in ipairs { '\\%a*command%f[%A]', '\\DeclareMathOperator%f[%A]', '\\def%f[%A]', '\\let%f[%A]' } do
              if formula:find(definition) then
                return formula
              end
            end

            return (formula:gsub('\\(%a+)', SUBSTITUTES))
          end

          -- What mhchem reads in place of the characters which models like to write into a chemical formula.
          local CHEMICAL_CHARACTERS = {
            ['·'] = '*', ['⋅'] = '*', ['•'] = '*', ['−'] = '-', ['–'] = '-', ['≡'] = '#',
            ['→'] = ' ->', ['←'] = ' <-', ['↔'] = ' <->', ['⇌'] = ' <=>', ['⇄'] = ' <=>'
          }

          local function with_known_characters(chemistry)
            for character, replacement in pairs(CHEMICAL_CHARACTERS) do
              chemistry = chemistry:gsub(character, replacement)
            end

            return chemistry
          end

          -- LaTeX reads the sign of a degree only as a command, and Word shows an empty box in front of that:
          local DEGREE = FORMAT == 'latex' and '{}^{\\circ}' or '°'

          -- MathJax reads \pu{8.314 J mol-1 K-1}, neither LaTeX nor Pandoc knows such a command.
          local function units_of(units)
            units = units:gsub('^%s+', ''):gsub('%s+$', ''):gsub('//', '/'):gsub('−', '-')
            units = units:gsub('°', DEGREE):gsub('µ', '{\\mu}'):gsub('μ', '{\\mu}'):gsub('Ω', '{\\Omega}')
            units = units:gsub('%^([+-]?%d+)', '^{%1}'):gsub('(%d)[eE]([+-]?%d+)', '%1\\cdot 10^{%2}')
            units = units:gsub('(%a)([+-]?%d+)', '%1^{%2}')
            units = units:gsub('·', '*'):gsub('%s*%*%s*', '\\cdot '):gsub('%s+', '\\,'):gsub('cdot\\,', 'cdot ')
            if IS_OPEN_DOCUMENT then
              return '{' .. units:gsub('\\?%a+', function(word) return word:find('^%a') and upright(word) end):gsub('/', upright('/')):gsub('°', upright('°')) .. '}'
            end

            return '{\\mathrm{' .. units .. '}}'
          end

          -- A character of ASCII could become a command of TeX, and the ones after it do nothing but control:
          local function character_of(prefix, digits)
            local code = tonumber(digits, prefix == 'x' and 16 or 10)
            if code and code >= 0xA0 and code <= 0x10FFFF and not (code >= 0xD800 and code <= 0xDFFF) then
              return '\\text{' .. utf8.char(code) .. '}'
            end
          end

          local function with_units_and_characters(formula)
            formula = formula:gsub('\\pu%s*(%b{})', function(units) return units_of(units:sub(2, -2)) end)
            return (formula:gsub('\\unicode%s*{%s*(x?)(%x+)%s*}', character_of))
          end

          if FORMAT == 'latex' then
            local used = {}
            local used_colors = pandoc.List {}

            -- LaTeX stops at any other character beyond ASCII in a chemical formula. Within a formula of its own, a dollar
            -- sign would end it:
            local function with_known_chemistry(formula)
              return (formula:gsub('\\ce%s*(%b{})', function(chemistry)
                chemistry = with_known_characters(chemistry)
                if not chemistry:find('$', 1, true) then
                  chemistry = chemistry:gsub('°', '$^{\\circ}$'):gsub('Δ', '$\\Delta$'):gsub('∆', '$\\Delta$')
                end

                return '\\ce' .. chemistry
              end))
            end

            -- The document defines the colors which LaTeX does not know. Within a formula, only a name works everywhere,
            -- also in \ce, so a number such as #ff0000 gets one.
            local function with_known_color(argument)
              local color = argument:match('^{%s*(.-)%s*}$')
              local digits = color:match('^#(%x+)$')
              if digits then
                digits = #digits == 3 and digits:gsub('.', '%0%0') or digits
                color = 'hex' .. digits:upper()
              else
                digits = WEB_COLORS[color:lower()]
              end

              if not digits or #digits ~= 6 then
                return argument
              end

              local definition = '\\providecolor{' .. color .. '}{HTML}{' .. digits:upper() .. '}'
              if not used_colors:includes(definition) then
                used_colors:insert(definition)
              end

              return '{' .. color .. '}'
            end

            local function with_known_colors(formula)
              for _, command in ipairs { '\\color', '\\textcolor', '\\colorbox', '\\fcolorbox', '\\fcolorbox%s*%b{}' } do
                formula = formula:gsub('(' .. command .. '%s*)(%b{})', function(start, color) return start .. with_known_color(color) end)
              end

              return formula
            end

            table.insert(rules, {
              Math = function(math)
                -- A line break in a formula, \\, starts no command, so it steps aside for a character no formula holds:
                local formula = with_substitutes(math.text:gsub('\\\\', '\0'))

                -- The font of LaTeX behind \mathbb has no digits, it would show some other sign:
                formula = formula:gsub('\\mathbb(%s*{?%s*%d)', '\\mathbf%1')
                formula = with_known_colors(with_known_chemistry(with_units_and_characters(formula)))
                for command in formula:gmatch('\\([A-Za-z]+)') do
                  used[command] = true
                end

                for environment in formula:gmatch('\\begin%s*{%s*([A-Za-z]+%*?)') do
                  used[environment] = true
                end

                math.text = formula:gsub('\0', '\\\\')
                return math
              end
            })

            table.insert(rules, {
              Pandoc = function(document)
                local preamble = pandoc.List {}
                local class_options = pandoc.List {}
                for _, support in ipairs(LATEX_SUPPORT) do
                  for name in support.names:gmatch('%S+') do
                    if used[name] then
                      if support.preamble ~= '' then
                        preamble:insert(pandoc.RawBlock('latex', support.preamble))
                      end

                      if support.class_option ~= '' then
                        class_options:insert(pandoc.MetaString(support.class_option))
                      end

                      break
                    end
                  end
                end

                if #used_colors > 0 then
                  preamble:insert(pandoc.RawBlock('latex', table.concat(used_colors, '\n')))
                end

                if #preamble > 0 then
                  document.meta['header-includes'] = pandoc.MetaBlocks(preamble)
                end

                if #class_options > 0 then
                  document.meta.classoption = pandoc.MetaList(class_options)
                end

                return document
              end
            })
          else
            -- What Pandoc knows no command for:
            local SYMBOLS = {
              degree = upright('°'), celsius = upright('°C'), ohm = '{\\Omega}', micro = '{\\mu}', perthousand = '\\text{‰}'
            }

            -- Pandoc knows only some of the arrows which take a label, in brackets the one below:
            local ARROWS = {
              xlongequal = { character = '=', command = '=' },
              xmapsto = { character = '↦', command = '\\longmapsto' },
              xleftrightarrow = { character = '↔', command = '\\longleftrightarrow' },
              xrightleftharpoons = { character = '⇌', command = '\\rightleftharpoons' },
              xleftrightharpoons = { character = '⇋', command = '\\leftrightharpoons' }
            }

            local function with_arrows(formula)
              formula = formula:gsub('\\(x%a+)%s*(%b[])%s*(%b{})', function(command, below, above)
                return ARROWS[command] and labeled_arrow(ARROWS[command], above:sub(2, -2), below:sub(2, -2))
              end)

              return (formula:gsub('\\(x%a+)%s*(%b{})', function(command, above)
                return ARROWS[command] and labeled_arrow(ARROWS[command], above:sub(2, -2))
              end))
            end

            -- A formula which holds anything the translation does not know keeps its command:
            local function with_translated_chemistry(formula)
              return (formula:gsub('\\ce%s*(%b{})', function(chemistry)
                return chemistry_to_math(with_known_characters(chemistry:sub(2, -2)))
              end))
            end

            -- An argument stands in braces, or it is a single command or character, as in \ket\psi.
            local ARGUMENTS = { '^%s*(%b{})()', '^%s*(\\%a+)()', '^%s*([^%s{}\\\0][\x80-\xBF]*)()' }

            local function read_argument(formula, position)
              for _, pattern in ipairs(ARGUMENTS) do
                local argument, next_position = formula:match(pattern, position)
                if argument then
                  return argument:match('^{(.*)}$') or argument, next_position
                end
              end
            end

            -- Replaces a command and its arguments. A command without all of them stays.
            local function replace_command(formula, command, count, translate)
              local position = 1
              while true do
                local first, last = formula:find('\\' .. command .. '%f[%A]', position)
                if not first then
                  return formula
                end

                local arguments = {}
                local rest = last + 1
                while rest and #arguments < count do
                  arguments[#arguments + 1], rest = read_argument(formula, rest)
                end

                if rest then
                  formula = formula:sub(1, first - 1) .. translate(table.unpack(arguments)) .. formula:sub(rest)
                  position = first
                else
                  position = last + 1
                end
              end
            end

            -- Replaces the bars of a formula, but none within braces.
            local function with_bars(formula, bar, limit)
              local groups = pandoc.List {}
              formula = formula:gsub('\\|', '\\Vert '):gsub('%b{}', function(group)
                groups:insert(group)
                return '{}'
              end)

              return (formula:gsub('|', bar, limit):gsub('{}', function() return groups:remove(1) end))
            end

            local function with_bra_ket(formula)
              formula = replace_command(formula, '[bB]ra', 1, function(state) return '{\\left\\langle ' .. state .. '\\right|}' end)
              formula = replace_command(formula, '[kK]et', 1, function(state) return '{\\left|' .. state .. '\\right\\rangle}' end)
              formula = replace_command(formula, '[kK]etbra', 2, function(ket, bra) return '{\\left|' .. ket .. '\\right\\rangle\\left\\langle ' .. bra .. '\\right|}' end)
              formula = replace_command(formula, '[bB]raket', 1, function(states) return '{\\left\\langle ' .. with_bars(states, '\\middle|') .. '\\right\\rangle}' end)
              return replace_command(formula, '[sS]et', 1, function(elements)
                if IS_OPEN_DOCUMENT then
                  return '{\\{' .. with_bars(elements, '\\,\\text{|}\\,', 1) .. '\\}}'
                end

                return '{\\left\\{' .. with_bars(elements, '\\,\\middle|\\,', 1) .. '\\right\\}}'
              end)
            end

            -- Models write a temperature as 20\,^\circ C, and an isotope as {}^{14}C:
            local function with_bases(formula)
              formula = formula:gsub('^%s*([%^_])', NOTHING .. '%1'):gsub('{}%s*([%^_])', NOTHING .. '%1')
              return (formula:gsub('(\\[,:;! ]%s*)([%^_])', '%1' .. NOTHING .. '%2'):gsub('([{~]%s*)([%^_])', '%1' .. NOTHING .. '%2'))
            end

            -- Pandoc drops the number of an equation without a word, so it stands behind the equation as text. Without the
            -- star, \tag puts it into brackets.
            local function with_equation_numbers(formula)
              formula = formula:gsub('\\tag%s*%*%s*(%b{})', '\\qquad\\text%1')
              return replace_command(formula, 'tag', 1, function(number) return '\\qquad\\text{(' .. number .. ')}' end)
            end

            local function with_symbols(formula)
              return (formula:gsub('\\not%s*\\mid%f[%A]', '\\nmid'):gsub('\\(%a+)', SYMBOLS))
            end

            local BARS_AND_ANGLES = {
              vert = '|', lvert = '|', rvert = '|', mid = '\\,|\\,', Vert = '‖', lVert = '‖', rVert = '‖', langle = '⟨', rangle = '⟩'
            }

            -- LibreOffice stops at a bar, such as those of |x| and P(A|B), and takes a charge for the start of a sum, see
            -- PandocChemistryRules. As text, they are what they look like, but a bar no longer grows with a fraction.
            local function with_safe_signs(formula)
              local texts = pandoc.List {}
              formula = formula:gsub('\\text%s*%b{}', function(text)
                texts:insert(text)
                return '\1'
              end)

              formula = formula:gsub('%^{(%d*)([+*-])}', '^{\\text{%1%2}}'):gsub('%^([+*-])', '^{\\text{%1}}')
              formula = formula:gsub('(%^{\\text{%d*)-}', '%1−}')
              formula = formula:gsub('(\\mathrm%s*)(%b{})', function(command, content) return command .. content:gsub('/', '\\text{/}') end)

              -- The columns of a table have bars as well, which LibreOffice does not show:
              formula = formula:gsub('\\begin%s*{array}%s*%b{}', function(start) return (start:gsub('|', '')) end)

              formula = formula:gsub('\\begin%s*{vmatrix}', '|\\begin{matrix}'):gsub('\\end%s*{vmatrix}', '\\end{matrix}|')
              formula = formula:gsub('\\begin%s*{Vmatrix}', '‖\\begin{matrix}'):gsub('\\end%s*{Vmatrix}', '\\end{matrix}‖')
              formula = formula:gsub('\\|', '‖'):gsub('\\(%a+)', BARS_AND_ANGLES)

              -- Text takes no size, such as \left. In a pair of sizes, a point stands for the sign which is missing:
              formula = formula:gsub('\\left%s*%.(.-\\right%s*[|\xE2])', '%1')
              for _, sign in ipairs { '|', '‖', '⟨', '⟩' } do
                for _, size in ipairs { 'left', 'middle', 'right', 'big[lmr]?', 'Big[lmr]?', 'bigg[lmr]?', 'Bigg[lmr]?' } do
                  formula = formula:gsub('\\' .. size .. '%s*' .. sign, sign)
                end

                formula = formula:gsub(sign, '\\text{' .. sign .. '}')
              end

              return (formula:gsub('\1', function() return texts:remove(1) end))
            end

            -- Pandoc leaves out the color of a formula, but it reads a formula only when it reads the color as well.
            local function with_plain_colors(formula)
              formula = formula:gsub('\\(t?e?x?t?color)%s*%b[]', '\\%1')
              formula = replace_command(formula, 'definecolor', 3, function() return '' end)
              formula = replace_command(formula, 'textcolor', 2, function(color, content) return '{\\color{' .. color .. '} {' .. content .. '}}' end)
              formula = replace_command(formula, 'colorbox', 2, function(_, content) return '\\text{' .. content .. '}' end)
              formula = replace_command(formula, 'fcolorbox', 3, function(_, _, content) return '\\text{' .. content .. '}' end)
              return (formula:gsub('\\color%s*(%b{})', function(color) return color:find('^{%s*%a+%s*}$') and '\\color' .. color or '' end))
            end

            -- Pandoc writes MathML only for a formula which it understands, no matter the format.
            local function is_understood(formula)
              local document = pandoc.Pandoc { pandoc.Plain { pandoc.Math('InlineMath', formula) } }
              return pandoc.write(document, 'html', { html_math_method = 'mathml' }):find('<math', 1, true) ~= nil
            end

            -- Chrome and Edge draw neither the line through a crossed-out term, which would then look like any other term,
            -- nor the box around a formula. Firefox and Safari draw both themselves, so the style leaves them out.
            local ENCLOSED_STYLE = [[
        <style>
          @supports (not (-moz-appearance: none)) and (not (font: -apple-system-body)) {
            menclose[notation$="diagonalstrike"] {
              --line: transparent calc(50% - 0.04em), currentColor calc(50% - 0.04em) calc(50% + 0.04em), transparent calc(50% + 0.04em);
              --up: linear-gradient(to bottom right, var(--line));
              --down: linear-gradient(to top right, var(--line));
              padding: 0.1em 0.2em;
            }
            menclose[notation="updiagonalstrike"] { background: var(--up); }
            menclose[notation="downdiagonalstrike"] { background: var(--down); }
            menclose[notation="updiagonalstrike downdiagonalstrike"] { background: var(--up), var(--down); }
            menclose[notation="box"] { border: 1px solid; padding: 0.2em; }
          }
        </style>]]

            local ENCLOSING_COMMANDS = { cancel = true, bcancel = true, xcancel = true, boxed = true }
            local holds_enclosed_term = false

            table.insert(rules, {
              Math = function(math)
                for command in math.text:gmatch('\\(%a+)') do
                  holds_enclosed_term = holds_enclosed_term or ENCLOSING_COMMANDS[command] == true
                end

                local formula = with_substitutes(math.text:gsub('\\\\', '\0'))
                formula = with_equation_numbers(with_translated_chemistry(with_units_and_characters(formula)))
                formula = with_plain_colors(with_bra_ket(with_arrows(with_bases(with_symbols(formula)))))
                formula = IS_OPEN_DOCUMENT and with_safe_signs(formula) or formula
                formula = formula:gsub('\0', '\\\\')
                if formula ~= math.text and is_understood(formula) then
                  math.text = formula
                  return math
                end
              end
            })

            table.insert(rules, {
              Pandoc = function(document)
                if holds_enclosed_term and FORMAT:match('html') then
                  document.meta['header-includes'] = pandoc.MetaBlocks { pandoc.RawBlock('html', ENCLOSED_STYLE) }
                  return document
                end
              end
            })
          end
        end
        """;

    private static string ToLua(WebColor color) => $"{color.Name.ToLowerInvariant()} = '{color.R:X2}{color.G:X2}{color.B:X2}'";

    private static string ToLua(KeyValuePair<string, string> substitute) => $"    ['{substitute.Key}'] = [==[{substitute.Value}]==],";

    private static string ToLua(LatexFormulaSupport support) => $"    {{ names = [==[{support.Names}]==], preamble = [==[{support.Preamble}]==], class_option = '{support.ClassOption}' }},";
}