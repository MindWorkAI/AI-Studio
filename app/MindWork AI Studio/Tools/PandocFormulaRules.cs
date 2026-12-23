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

          -- What mhchem reads in place of the characters which models like to write into a chemical formula. LaTeX stops
          -- at every other character beyond ASCII.
          local CHEMICAL_CHARACTERS = {
            ['·'] = '*', ['⋅'] = '*', ['•'] = '*', ['−'] = '-', ['–'] = '-', ['≡'] = '#',
            ['→'] = ' ->', ['←'] = ' <-', ['↔'] = ' <->', ['⇌'] = ' <=>', ['⇄'] = ' <=>'
          }

          local function with_chemical_characters(chemistry)
            for character, replacement in pairs(CHEMICAL_CHARACTERS) do
              chemistry = chemistry:gsub(character, replacement)
            end

            -- Within a formula of its own, a dollar sign would end it:
            if not chemistry:find('$', 1, true) then
              chemistry = chemistry:gsub('°', '$^{\\circ}$'):gsub('Δ', '$\\Delta$'):gsub('∆', '$\\Delta$')
            end

            return chemistry
          end

          -- MathJax reads \pu{8.314 J mol-1 K-1}, LaTeX knows no such command.
          local function units_of(units)
            units = units:gsub('^%s+', ''):gsub('%s+$', ''):gsub('//', '/'):gsub('−', '-')
            units = units:gsub('°', '{}^{\\circ}'):gsub('µ', '{\\mu}'):gsub('μ', '{\\mu}'):gsub('Ω', '{\\Omega}')
            units = units:gsub('%^([+-]?%d+)', '^{%1}'):gsub('(%d)[eE]([+-]?%d+)', '%1\\cdot 10^{%2}')
            units = units:gsub('(%a)([+-]?%d+)', '%1^{%2}')
            units = units:gsub('·', '*'):gsub('%s*%*%s*', '\\cdot '):gsub('%s+', '\\,'):gsub('cdot\\,', 'cdot ')
            return '{\\mathrm{' .. units .. '}}'
          end

          -- A character of ASCII could become a command of TeX, and the ones after it do nothing but control:
          local function character_of(prefix, digits)
            local code = tonumber(digits, prefix == 'x' and 16 or 10)
            if code and code >= 0xA0 and code <= 0x10FFFF and not (code >= 0xD800 and code <= 0xDFFF) then
              return '\\text{' .. utf8.char(code) .. '}'
            end
          end

          local function for_latex(formula)
            formula = formula:gsub('\\pu%s*(%b{})', function(units) return units_of(units:sub(2, -2)) end)
            formula = formula:gsub('\\ce%s*(%b{})', function(chemistry) return '\\ce' .. with_chemical_characters(chemistry) end)
            return (formula:gsub('\\unicode%s*{%s*(x?)(%x+)%s*}', character_of))
          end

          if FORMAT == 'latex' then
            local used = {}
            local used_colors = pandoc.List {}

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
                local formula = with_known_colors(for_latex((math.text:gsub('\\\\', '\0'))))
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
              degree = '{{}^{\\circ}}', celsius = '{{}^{\\circ}\\mathrm{C}}', ohm = '{\\Omega}', micro = '{\\mu}', perthousand = '\\text{‰}'
            }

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

            -- LibreOffice reads a bar without \left, \middle, or \right as the logical or, and |a⟩ as an error.
            local function with_bra_ket(formula)
              formula = replace_command(formula, '[bB]ra', 1, function(state) return '{\\left\\langle ' .. state .. '\\right|}' end)
              formula = replace_command(formula, '[kK]et', 1, function(state) return '{\\left|' .. state .. '\\right\\rangle}' end)
              formula = replace_command(formula, '[kK]etbra', 2, function(ket, bra) return '{\\left|' .. ket .. '\\right\\rangle\\left\\langle ' .. bra .. '\\right|}' end)
              formula = replace_command(formula, '[bB]raket', 1, function(states) return '{\\left\\langle ' .. with_bars(states, '\\middle|') .. '\\right\\rangle}' end)
              return replace_command(formula, '[sS]et', 1, function(elements) return '{\\left\\{' .. with_bars(elements, '\\,\\middle|\\,', 1) .. '\\right\\}}' end)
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

            table.insert(rules, {
              Math = function(math)
                local formula = math.text:gsub('\\\\', '\0')
                formula = with_plain_colors(with_bra_ket(formula:gsub('\\(%a+)', SYMBOLS)))
                formula = formula:gsub('\0', '\\\\')
                if formula ~= math.text and is_understood(formula) then
                  math.text = formula
                  return math
                end
              end
            })
          end
        end
        """;

    private static string ToLua(WebColor color) => $"{color.Name.ToLowerInvariant()} = '{color.R:X2}{color.G:X2}{color.B:X2}'";

    private static string ToLua(LatexFormulaSupport support) => $"    {{ names = [==[{support.Names}]==], preamble = [==[{support.Preamble}]==], class_option = '{support.ClassOption}' }},";
}